using System;
using System.Collections.Generic;
using UnityEngine;

// Only the room owner runs the throwing solver. Remote players interpolate samples;
// a reliable transition carries the exact final pose, including edge-on and face-down landings.
internal sealed class CoopCardFlights
{
    const float Interval = 1f / 15f;
    const float MaxPredictionTime = .45f;
    const float MaxLeadTime = .15f;
    const float LeadDecayRate = .35f;
    sealed class Flight
    {
        public WorldCard Card;
        public CoopCardMessage State;
        public Vector3 From;
        public Quaternion FromRotation;
        public float SampleTime;
        public float PredictionTime;
        public float CheckedHorizon;
        public float LeadExpiresAt;
        public uint Sequence;
    }

    readonly bool host;
    readonly Action<CoopCardMessage> sendMotion, commit;
    readonly Dictionary<Guid, Flight> tracked = new Dictionary<Guid, Flight>();
    readonly List<CoopCardMessage> transitions = new List<CoopCardMessage>();
    float nextSample;

    public CoopCardFlights(bool host, Action<CoopCardMessage> sendMotion, Action<CoopCardMessage> commit)
    {
        this.host = host;
        this.sendMotion = sendMotion;
        this.commit = commit;
    }

    public void Forget(Guid id) => tracked.Remove(id);

    public bool IsPredicted(Guid id) => tracked.TryGetValue(id, out var f) && f.State.Action == CoopCardAction.Throw;

    public void Start(WorldCard card, CoopCardMessage m)
    {
        if (host)
        {
            if (!card.IsPhysicsSimulating)
                card.DropWithPhysics(m.Velocity, releasePose: new Pose(m.Position, m.Rotation));
        }
        else if (tracked.TryGetValue(m.Card, out var prediction) && prediction.State.Action == CoopCardAction.Throw
            && prediction.State.Request == m.Request && m.Action == CoopCardAction.Flight)
        {
            // Keep the Q press's presentation clock until the first authoritative motion sample.
            float now = Time.unscaledTime;
            float lead = Mathf.Min(now - prediction.SampleTime, MaxLeadTime);
            prediction.LeadExpiresAt = now + lead / LeadDecayRate;
            prediction.State = m;
            return;
        }
        else ShowGround(card, m.Position, m.Rotation, true);
        tracked[m.Card] = new Flight { Card = card, State = m, From = card.transform.position,
            FromRotation = card.transform.rotation, SampleTime = Time.unscaledTime,
            PredictionTime = host ? 0f : PredictionTime(m, Interval * 2f), CheckedHorizon = Interval * 2f };
    }

    // Bridge a few missing 15 Hz poses. A missed update near a wall or floor must not
    // extrapolate through it. Only the host decides impacts, pickups and the final pose.
    static float PredictionTime(CoopCardMessage m, float horizon)
    {
        if (m.Velocity.sqrMagnitude < .0001f) return 0f;
        int mask = CoopActorCollision.EnvironmentMask(Physics.DefaultRaycastLayers & ~CardLayers.WorldCardMask);
        // Short chords follow the arc through the apex and stop extrapolation at the floor.
        Vector3 start = m.Position;
        int segments = Mathf.Max(1, Mathf.CeilToInt(horizon / .15f));
        for (int i = 1; i <= segments; i++)
        {
            float endTime = horizon * i / segments;
            Vector3 end = Predict(m, endTime);
            Vector3 delta = end - start;
            float length = delta.magnitude;
            if (length > .0001f && Physics.Raycast(start, delta / length, out var hit, length, mask, QueryTriggerInteraction.Ignore))
                return horizon * (i - 1 + hit.distance / length) / segments;
            start = end;
        }
        return horizon;
    }

    static Vector3 Predict(CoopCardMessage m, float time) =>
        m.Position + (m.Velocity + .5f * time * Physics.gravity) * time;

    public void Land(WorldCard card, CoopCardMessage m)
    {
        if (host && card.IsPhysicsSimulating && tracked.TryGetValue(m.Card, out var f))
        {
            // Keep the real sleeping body. Removing a support or hitting this pile can wake it again.
            f.State = m;
            f.Sequence = 0;
            return;
        }
        bool wasInFlight = tracked.Remove(m.Card);
        if (wasInFlight && !host)
        {
            // The same two-sided replica stays on the floor. Its reliable pose is final.
            card.transform.SetPositionAndRotation(m.Position, m.Rotation);
            CardGroundStack.TrackPhysicsPose(card);
            return;
        }
        ShowGround(card, m.Position, m.Rotation, wasInFlight || m.PhysicalPose != 0);
    }

    public static void ShowGround(WorldCard card, Vector3 position, Quaternion rotation, bool replicatedPhysics = false)
    {
        CardGroundStack.Untrack(card);
        card.SetGroundStackLayer(0);
        card.SetGroundShowsBack(false);
        card.PlaceOnSurface(null, position, rotation, replicatedPhysics);
        card.RegisterForInstancedGround();
        CardGroundStack.TrackPhysicsPose(card);
    }

    public void Sample(CoopCardMessage m)
    {
        if (!tracked.TryGetValue(m.Card, out var f) || m.Revision != f.State.Revision || m.Request <= f.Sequence) return;
        f.Sequence = m.Request;
        f.From = f.Card.transform.position;
        f.FromRotation = f.Card.transform.rotation;
        f.State.Position = m.Position;
        f.State.Rotation = m.Rotation;
        f.State.Velocity = m.Velocity;
        f.SampleTime = Time.unscaledTime;
        f.CheckedHorizon = Interval * 2f + RemainingLead(f, f.SampleTime);
        f.PredictionTime = PredictionTime(m, f.CheckedHorizon);
    }

    // The thrower's local card can already be one round trip ahead of the first sample.
    // Pay that lead back gradually instead of pulling the card back towards the hand.
    static float RemainingLead(Flight f, float now) => Mathf.Max(0f, (f.LeadExpiresAt - now) * LeadDecayRate);

    public void Tick()
    {
        if (tracked.Count == 0) return;
        float now = Time.unscaledTime;
        if (host && now < nextSample) return;
        nextSample = now + Interval;
        transitions.Clear();
        foreach (var f in tracked.Values)
        {
            var card = f.Card;
            if (!card) continue;
            if (!host)
            {
                float elapsed = now - f.SampleTime;
                float t = Mathf.Clamp01(elapsed / Interval);
                float ahead = f.Sequence == 0 ? elapsed : elapsed + RemainingLead(f, now);
                if (ahead > f.CheckedHorizon && f.PredictionTime >= f.CheckedHorizon && f.CheckedHorizon < MaxPredictionTime)
                {
                    // Only missing samples need longer collision queries. Normal updates use one short chord.
                    f.CheckedHorizon = MaxPredictionTime;
                    f.PredictionTime = PredictionTime(f.State, f.CheckedHorizon);
                }
                var predicted = Predict(f.State, Mathf.Min(ahead, f.PredictionTime));
                card.transform.SetPositionAndRotation(Vector3.Lerp(f.From, predicted, f.Sequence == 0 ? 1f : t),
                    Quaternion.Slerp(f.FromRotation, f.State.Rotation, t));
                CardGroundStack.TrackPhysicsPose(card);
                continue;
            }
            var body = card.PhysicsBody;
            bool sleeping = !body || body.IsSleeping();
            var m = f.State;
            if (m.Action == CoopCardAction.Ground && sleeping) continue;
            m.Position = body ? body.position : card.transform.position;
            m.Rotation = body ? body.rotation : card.transform.rotation;
            m.Velocity = sleeping ? Vector3.zero : body.linearVelocity;
            if (sleeping || m.Action == CoopCardAction.Ground)
            {
                m.Action = sleeping ? CoopCardAction.Ground : CoopCardAction.Flight;
                transitions.Add(m);
            }
            else
            {
                m.Action = CoopCardAction.Motion;
                m.Request = ++f.Sequence;
                sendMotion(m);
            }
        }
        foreach (var m in transitions) commit(m);
    }
}
