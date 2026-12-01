#if UNITY_EDITOR || TCG_COOP_SIMULATION
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Local peers use the same authority checks, scene inventory and hand anchors as Steam guests.
public sealed class CoopBotShop : MonoBehaviour
{
    enum Work { Idle, Fetch, PickUp, Carry, Place, Walk, OpenPack, CollectPack, Gather }
    sealed class Bot
    {
        public ulong Id;
        public NavMeshAgent Agent;
        public CoopAvatarView View;
        public readonly NavMeshPath Path = new NavMeshPath();
        public readonly Queue<Guid> CarriedCards = new Queue<Guid>();
        public Work Work;
        public Guid Item, Slot;
        public bool Holding, Pack;
        public int Placements, Trips;
        public int NextGatherAt;
        public float Wait, Deadline, WalkSpeed;
        public Bot GivingWayTo;
        public Vector3 ResumeAt, PassingDirection;
        public float YieldDeadline, NextEncounter;
        public Vector3 Look;
    }

    static readonly ulong[] peers = { 1, 2, 3, 4 };

    sealed class BotRoster : ICoopShopRoster, ICoopVoiceSettings
    {
        readonly string[] names = new string[peers.Length];
        readonly HashSet<ulong> muted = new HashSet<ulong>();
        public ulong LocalId => peers[0];
        public IReadOnlyList<ulong> Players => peers;
        public IReadOnlyList<string> Members => names;
        public bool VoiceEnabled { get; private set; } = true;
        public bool IsMuted(ulong id) => muted.Contains(id);
        public void ToggleMute(ulong id)
        {
            if (!muted.Remove(id)) muted.Add(id);
            CoopSession.Notify();
        }
        public void SetVoiceEnabled(bool enabled) { VoiceEnabled = enabled; CoopSession.Notify(); }
        public bool IsSpeaking(ulong id) => id == LocalId && VoiceEnabled && Application.isFocused
            && !GamePause.IsPaused && Input.GetKey(KeyCode.V);

        public void UpdateNames()
        {
            string name = (CoopSession.Rooms as ICoopPlayerProfile)?.DisplayName;
            names[0] = string.IsNullOrWhiteSpace(name) ? Localization.Get("coop.local_player") : CoopSession.SingleLineName(name);
            for (int i = 1; i < names.Length; i++)
                names[i] = Localization.Format(LocalizationKeys.CoopBotNumber, i);
        }
    }
    readonly Bot[] bots = new Bot[3];
    readonly List<Guid> cards = new List<Guid>(), slabs = new List<Guid>(), packs = new List<Guid>();
    readonly Dictionary<(string, int), List<Guid>> destinations = new Dictionary<(string, int), List<Guid>>();
    readonly System.Random random = new System.Random(3181);
    readonly List<WorldCard> nearbyCards = new List<WorldCard>(128);
    Transform player;
    CoopShopCards shop;
    ShopDogArea area;
    static bool requested;
    public int RegularPlacements { get; private set; }
    public int SlabPlacements { get; private set; }
    public int PacksOpened { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRoom()
    {
        requested = false;
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
    }

    public static void Begin()
    {
        if (!CoopSession.CanEnter || CoopSession.Rooms?.InRoom == true) return;
        var roster = new BotRoster();
        roster.UpdateNames();
        CoopSession.TestRoster = roster;
        requested = true;
        CoopSession.BeginShop();
    }

    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (!requested) return;
        if (scene.name == GameScenes.MainMenu) { requested = false; return; }
        if (scene.name != GameScenes.CoopShop) return;
        requested = false;
        new GameObject("Local co-op bot shop").AddComponent<CoopBotShop>();
    }

    void OnEnable() { Localization.LanguageChanged += RefreshBotNames; RefreshBotNames(); }
    void OnDisable() => Localization.LanguageChanged -= RefreshBotNames;

    void RefreshBotNames()
    {
        (CoopSession.TestRoster as BotRoster)?.UpdateNames();
        for (int i = 0; i < bots.Length; i++)
        {
            var bot = bots[i];
            if (bot?.View)
                bot.View.SetPlayerName(Localization.Format(LocalizationKeys.CoopBotNumber, i + 1), CoopPlayerColors.For(bot.Id, peers), bot.Id);
        }
    }

    void Update()
    {
        if (shop == null)
        {
            if (!CardInstancedRenderManager.IsGameplayReady) return;
            if (!area) area = FindAnyObjectByType<ShopDogArea>();
            if (!area) return;
            area.EnsureNavigation();
            if (!area.IsReady) return;
            var controller = FindAnyObjectByType<FirstPersonController>();
            if (controller) StartRoom(controller);
            return;
        }
        MoveBots();
        foreach (var bot in bots) Step(bot);
        shop.Tick();
    }

    void StartRoom(FirstPersonController owner)
    {
        player = owner.transform;
        var capsule = owner.GetComponent<CharacterController>();
        float feet = capsule.center.y - capsule.height * .5f;
        if (!area.TryApproach(area.SpawnPoint, 1.25f, out var fallback)) return;
        for (int i = 0; i < bots.Length; i++)
        {
            var desired = player.TransformPoint(new Vector3((i - 1) * 1.2f, feet, 2.6f + i % 2));
            if (!area.TryApproach(desired, 2f, out var position)) position = fallback;
            var actor = new GameObject("Bot " + (i + 1));
            actor.SetActive(false);
            actor.transform.SetParent(transform, false);
            actor.transform.SetPositionAndRotation(position, player.rotation);
            var agent = actor.AddComponent<NavMeshAgent>();
            agent.agentTypeID = ShopDogArea.AgentTypeId;
            CoopActorCollision.ConfigureAgent(agent);
            agent.height = 1.68f;
            agent.speed = owner.WalkingSpeed;
            agent.acceleration = 5f;
            agent.updateRotation = false;
            agent.updatePosition = false;
            agent.stoppingDistance = .12f;
            agent.updateUpAxis = false;
            actor.SetActive(true);
            var view = actor.AddComponent<CoopAvatarView>();
            int character = (CoopAppearance.Character(CoopAppearance.Selected) + i + 1) % CoopAppearance.Characters;
            view.Configure(CoopAppearance.SavedAppearance(character), wardrobe: CoopAppearance.SavedWardrobe(character));
            view.WalkingSpeed = owner.WalkingSpeed;
            ulong id = peers[i + 1];
            bots[i] = new Bot { Id = id, Agent = agent, View = view, WalkSpeed = agent.speed, Wait = Time.time + .4f * i };
        }
        RefreshBotNames();
        shop = new CoopShopCards(1, 1, peers, (_, __) => { }, Actor);
        foreach (var entry in shop.BotLayout.Cards)
            (entry.Value.UsesPsaSlab ? slabs : cards).Add(entry.Key);
        foreach (var pack in FindObjectsByType<WorldBoosterPack>())
            if (shop.BotLayout.PackId(pack, out var id)) packs.Add(id);
        foreach (var pair in shop.BotLayout.SlotIds)
        {
            (string, int) key;
            if (pair.Key is PsaCabinetSlot psa) key = (null, psa.SlotNumber);
            else
            {
                var slot = (CardShelfSlot)pair.Key;
                key = (slot.GetComponentInParent<CardShelf>().CategoryId, slot.SlotNumber);
            }
            if (!destinations.TryGetValue(key, out var matches)) destinations.Add(key, matches = new List<Guid>());
            matches.Add(pair.Value);
        }
    }

    Transform Actor(ulong id)
    {
        if (id == peers[0]) return player;
        var agent = bots[(int)id - 2]?.Agent;
        return agent ? agent.transform : null;
    }

    void MoveBots()
    {
        foreach (var bot in bots)
        {
            var agent = bot.Agent;
            if (!agent.isOnNavMesh) continue;
            var from = agent.transform.position;
            var to = agent.nextPosition;
            float fraction = TravelFraction(bot, from, to);
            if (fraction < 1f)
            {
                var contact = Vector3.Lerp(from, to, fraction);
                var side = Vector3.Cross(Vector3.up, to - contact);
                var bypass = contact + side;
                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (!NavMesh.Raycast(contact, bypass, out _, filter))
                    contact = Vector3.Lerp(contact, bypass, TravelFraction(bot, contact, bypass));
                agent.nextPosition = contact;
            }
            agent.transform.position = agent.nextPosition;
        }
    }

    float TravelFraction(Bot bot, Vector3 from, Vector3 to)
    {
        float fraction = CoopActorCollision.TravelFraction(from, to, player.position);
        foreach (var other in bots)
            if (other != bot)
                fraction = Mathf.Min(fraction, CoopActorCollision.TravelFraction(from, to, other.Agent.transform.position));
        return fraction;
    }
    bool Claimed(Guid id)
    {
        foreach (var other in bots) if (other.Item == id || other.Slot == id) return true;
        return false;
    }

    void Step(Bot b)
    {
        var agent = b.Agent;
        if (!agent.isOnNavMesh) return;
        if (b.GivingWayTo != null && Yielding(b)) return;
        if (b.Work == Work.Idle)
        {
#if TCG_SILENT_QA
            if (controlledWalks) return;
#endif
            if (Time.time < b.Wait) return;
            bool tour = b.Placements > b.Trips;
            if (tour && Patrol(b)) { b.Trips++; return; }
            bool seekPack = b.Id == 4 && b.Placements % 3 == 0;
            if (seekPack && Fetch(b, packs, true)) return;
            var preferred = b.Id == 3 ? slabs : cards;
            if (!Fetch(b, preferred, false) && !Fetch(b, preferred == cards ? slabs : cards, false))
            {
                b.Wait = Time.time + .75f;
                Patrol(b);
            }
            return;
        }
        if (Time.time > b.Deadline) { Finish(b); return; }
        if (b.Work == Work.Fetch || b.Work == Work.Carry || b.Work == Work.Walk)
        {
            if (agent.pathPending) return;
            if (agent.remainingDistance > agent.stoppingDistance + .035f)
            {
                if (!TryGiveWay(b)) FollowPath(b);
                return;
            }
            StopAtTarget(agent);
            if (b.Work == Work.Walk) { Finish(b); return; }
            b.Work = b.Work == Work.Carry ? Work.Place : Work.PickUp;
            b.View.ReachFor(b.Look, .65f);
            b.Wait = Time.time + .45f;
        }
        TurnTowards(agent.transform, b.Look - agent.transform.position);
        if (Time.time < b.Wait) return;
        if (b.Work == Work.PickUp)
        {
            if (!shop.BotAction(b.Id, CoopCardAction.Take, b.Item)) { Finish(b); return; }
            b.Holding = true;
            if (b.Pack) { b.Work = Work.OpenPack; b.Wait = Time.time + 1.15f; return; }
            if (b.Id == 2 && b.Placements >= b.NextGatherAt)
            {
                b.Work = Work.Gather;
                b.Wait = Time.time + .5f;
                return;
            }
            if (!Carry(b)) Finish(b);
        }
        else if (b.Work == Work.Gather)
        {
            // Pick nearby ground cards one at a time using the same capacity and ownership checks as guests.
            if (b.CarriedCards.Count + 1 < CardDimensions.MaxHandSize && GatherNext(b))
            {
                b.Wait = Time.time + .48f;
                return;
            }
            b.NextGatherAt = b.Placements + Mathf.Max(3, b.CarriedCards.Count + 2);
            if (b.CarriedCards.Count > 0)
            {
                var id = b.CarriedCards.Peek();
                var hand = PlayerCardHand.Instance;
                if (shop.BotThrow(b.Id, id, b.Agent.transform.forward * hand.ThrowSpeed))
                {
                    b.CarriedCards.Dequeue();
                }
            }
            if (!Carry(b)) Finish(b);
        }
        else if (b.Work == Work.OpenPack)
        {
            if (!shop.BotAction(b.Id, CoopCardAction.OpenPack, b.Item)) { Finish(b); return; }
            b.Work = Work.CollectPack;
            b.Wait = Time.time + PackOpenSequence.TimeUntilCollect(PlayerCardHand.Instance, CardDimensions.CardsPerBoosterPack);
            b.Deadline = b.Wait + 5f;
        }
        else if (b.Work == Work.CollectPack)
        {
            var products = shop.BotLayout.Products(b.Item);
            if (!shop.BotAction(b.Id, CoopCardAction.Collect, products[0]))
            {
                Finish(b); return;
            }
            PacksOpened++;
            foreach (var id in products)
            {
                b.CarriedCards.Enqueue(id);
                cards.Add(id);
            }
            b.Holding = false;
            Finish(b);
        }
        else if (b.Work == Work.Place)
        {
            var slot = shop.BotLayout.Slots[b.Slot];
            var card = shop.BotLayout.Cards[b.Item];
            if (slot.CorrectFor(card) && shop.BotAction(b.Id, CoopCardAction.Shelve, b.Item, b.Slot))
            {
                b.Holding = false;
                b.Placements++;
                if (card.UsesPsaSlab) SlabPlacements++; else RegularPlacements++;
            }
            Finish(b);
        }
    }

    // The dog shares the NavMesh with us and must be able to pass through players.
    // Reserve passing space only between simulated people. A yielding bot keeps its task and hand.
    bool TryGiveWay(Bot b)
    {
        if (Time.time < b.NextEncounter) return false;
        b.NextEncounter = Time.time + .18f;
        var agent = b.Agent;
        Vector3 here = agent.transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(agent.steeringTarget - here, Vector3.up).normalized;
        foreach (var other in bots)
        {
            if (other.Id >= b.Id || other.GivingWayTo != null || !other.Agent.hasPath) continue;
            Vector3 there = other.Agent.transform.position;
            Vector3 travel = Vector3.ProjectOnPlane(other.Agent.steeringTarget - there, Vector3.up).normalized;
            Vector3 separation = there - here;
            float ahead = Vector3.Dot(separation, forward);
            if (Mathf.Abs(separation.y) > 1.35f || ahead < .06f || ahead > 2.9f ||
                Vector3.Dot(travel, forward) > -.45f ||
                Vector3.ProjectOnPlane(separation, Vector3.up).sqrMagnitude - ahead * ahead > .78f * .78f) continue;

            Vector3 side = Vector3.Cross(Vector3.up, travel);
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            // Try the nearest pocket first. On a single-file stair, search back to its landing.
            for (int step = 0; step <= 10; step++)
            for (int sign = 1; sign >= -1; sign -= 2)
            {
                var target = here + side * (sign * .98f) + travel * (step * .65f);
                if (!NavMesh.SamplePosition(target, out var hit, .65f + step * .48f, filter) ||
                    Mathf.Abs(Vector3.Dot(hit.position - there, side)) < .78f ||
                    Mathf.Abs(hit.position.y - here.y) > step * .69f + .35f ||
                    !agent.CalculatePath(hit.position, b.Path) || b.Path.status != NavMeshPathStatus.PathComplete) continue;
                var dest = agent.destination;
                if (!agent.SetPath(b.Path)) continue;
                b.ResumeAt = dest;
                b.GivingWayTo = other;
#if TCG_SILENT_QA
                QaPasses++;
#endif
                b.PassingDirection = travel;
                b.YieldDeadline = Time.time + 8f;
                agent.isStopped = false;
                return true;
            }
        }
        return false;
    }

    bool Yielding(Bot b)
    {
        var agent = b.Agent;
        var other = b.GivingWayTo.Agent;
        float past = Vector3.Dot(other.transform.position - agent.transform.position, b.PassingDirection);
        if (past < .65f && other.hasPath && Time.time < b.YieldDeadline)
        {
            b.Deadline += Time.deltaTime;
            if (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + .035f) FollowPath(b);
            return true;
        }
        b.GivingWayTo = null;
        b.NextEncounter = Time.time + .45f;
        if (agent.CalculatePath(b.ResumeAt, b.Path) && b.Path.status == NavMeshPathStatus.PathComplete && agent.SetPath(b.Path))
        {
            agent.isStopped = true;
            return false;
        }
        Finish(b);
        return true;
    }

    void FollowPath(Bot b)
    {
        var agent = b.Agent;
        var body = agent.transform;
        Vector3 heading = Vector3.ProjectOnPlane(agent.steeringTarget - body.position, Vector3.up);
        if (heading.sqrMagnitude < .0001f)
        {
            agent.isStopped = false;
            return;
        }

        // Face a new route before stepping away. At a corner let the agent brake
        // while the model turns so it does not travel sideways at full speed.
        float turn = Vector3.Angle(body.forward, heading);
        if (agent.isStopped)
        {
            TurnTowards(body, heading);
            if (turn > 20f) return;
            agent.isStopped = false;
        }
        else
        {
            Vector3 motion = Vector3.ProjectOnPlane(agent.velocity, Vector3.up);
            TurnTowards(body, motion.sqrMagnitude > .04f && turn < 55f ? motion : heading);
        }

        float cornerPace = Mathf.Lerp(1f, .4f, Mathf.InverseLerp(25f, 95f, turn));
        // NavMesh limits its three-dimensional desired velocity. On descent this
        // otherwise spends part of the normal walking speed on the vertical component.
        var desired = agent.desiredVelocity;
        float planar = Vector3.ProjectOnPlane(desired, Vector3.up).magnitude;
        float downhillSpeedScale = desired.y < -.05f && planar > .1f ? Mathf.Min(1.6f, desired.magnitude / planar) : 1f;
        agent.speed = Mathf.MoveTowards(agent.speed, b.WalkSpeed * cornerPace * downhillSpeedScale, 3f * Time.deltaTime);
    }

    static void TurnTowards(Transform body, Vector3 direction)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < .0001f) return;
        body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(direction), 260f * Time.deltaTime);
    }

    bool Fetch(Bot b, List<Guid> items, bool pack)
    {
        if (items.Count == 0) return false;
        int start = random.Next(items.Count);
        for (int i = 0; i < Mathf.Min(items.Count, 16); i++)
        {
            Guid id = items[(start + i) % items.Count];
            if (Claimed(id) || !shop.BotCanFetch(id)) continue;
            Vector3 target;
            if (pack)
            {
                var physical = shop.BotLayout.AvailablePack(id);
                if (!physical || physical.State != WorldBoosterPack.PackState.World) continue;
                target = physical.transform.position;
            }
            else
            {
                var card = shop.BotLayout.Cards[id];
                if (!card || card.IsInHand || card.IsFlyingToShelf || card.HasShelfPlacementFeedback || !FindSlot(b, card)) continue;
                target = card.transform.position;
            }
            if (Route(b, target, Work.Fetch)) { b.Item = id; b.Pack = pack; return true; }
            b.Slot = default;
        }
        return false;
    }

    bool GatherNext(Bot b)
    {
        Vector3 center = b.Agent.transform.position;
        CardGroundStack.CollectNearby(center, 2.2f, nearbyCards);
        foreach (var card in nearbyCards)
        {
            if (!card || card.IsInHand || (card.transform.position - center).sqrMagnitude > 2.2f * 2.2f
                || !shop.BotLayout.CardIds.TryGetValue(card, out var id) || Claimed(id) || !shop.BotCanFetch(id)) continue;
            if (!shop.BotAction(b.Id, CoopCardAction.Take, id)) continue;
            b.CarriedCards.Enqueue(id);
            b.View.ReachFor(card.transform.position, .4f);
            return true;
        }
        return false;
    }

    bool FindSlot(Bot b, WorldCard card)
    {
        b.Slot = default;
        var key = card.UsesPsaSlab ? ((string)null, card.PsaSlotNumber) : (card.ShelfCategoryId, card.ShelfSlotNumber);
        if (!destinations.TryGetValue(key, out var slots)) return false;
        int start = random.Next(slots.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            Guid id = slots[(start + i) % slots.Count];
            var slot = shop.BotLayout.Slots[id];
            if (Claimed(id) || !slot.CanPlace(card) || !slot.CorrectFor(card)) continue;
            b.Slot = id; return true;
        }
        return false;
    }

    bool Carry(Bot b) => Route(b, shop.BotLayout.Slots[b.Slot].Position, Work.Carry);

    bool Patrol(Bot b)
    {
        var points = area.ReachablePatrolPoints;
        if (points.Count == 0) return false;
        float currentFloor = area.FloorBelow(b.Agent.transform.position.y);
        int start = random.Next(points.Count);
        int attempts = 0;
        for (int i = 0; i < points.Count && attempts < 3; i++)
        {
            var target = points[(start + i) % points.Count];
            if (area.FloorBelow(target.y) == currentFloor) continue;
            attempts++;
            if (SetRoute(b, target, target, Work.Walk)) return true;
        }
        return false;
    }

    bool Route(Bot b, Vector3 target, Work work)
        => area.TryApproach(target, 1.65f, out var approach) && SetRoute(b, approach, target, work);

    bool SetRoute(Bot b, Vector3 approach, Vector3 target, Work work)
    {
        if (!b.Agent.CalculatePath(approach, b.Path)
            || b.Path.status != NavMeshPathStatus.PathComplete || !b.Agent.SetPath(b.Path)) return false;
        b.Agent.isStopped = true;
        b.Work = work; b.Look = target; b.Deadline = Time.time + 70f;
        return true;
    }

    void DropCarriedItem(Bot b)
    {
        var hand = PlayerCardHand.Instance;
        if (hand && shop.BotThrow(b.Id, b.Item, b.Agent.transform.forward * hand.ThrowSpeed)) return;
        shop.BotAction(b.Id, CoopCardAction.Return, b.Item);
    }

    static void StopAtTarget(NavMeshAgent agent)
    {
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        agent.ResetPath();
    }

    void Finish(Bot b)
    {
        if (b.Holding && b.Work == Work.CollectPack) shop.BotAction(b.Id, CoopCardAction.CancelPack, b.Item);
        if (b.Holding) DropCarriedItem(b);
        StopAtTarget(b.Agent);
        b.Holding = b.Pack = false;
        b.Item = b.Slot = default;
        while (b.CarriedCards.Count > 0)
        {
            b.Item = b.CarriedCards.Dequeue();
            if (FindSlot(b, shop.BotLayout.Cards[b.Item]) && Carry(b)) { b.Holding = true; return; }
            DropCarriedItem(b);
            b.Item = b.Slot = default;
        }
        b.Work = Work.Idle;
        b.Wait = Time.time + .65f;
    }

#if TCG_SILENT_QA
    bool controlledWalks;
    internal int QaPasses { get; private set; }
    internal void QaPrepareWalks()
    {
        controlledWalks = true;
        foreach (var b in bots) { b.Agent.ResetPath(); b.Work = Work.Idle; b.GivingWayTo = null; }
    }
    internal bool QaFetchPack(ulong id, Guid item)
    {
        var bot = bots[(int)id - 2];
        var pack = shop.BotLayout.AvailablePack(item);
        if (!pack || !Route(bot, pack.transform.position, Work.Fetch)) return false;
        bot.Item = item;
        bot.Pack = true;
        return true;
    }
    internal bool QaReadingPack(ulong id) => bots[(int)id - 2].Work == Work.CollectPack;
    internal bool QaWalk(ulong id, Vector3 goal)
    {
        var bot = bots[(int)id - 2];
        return SetRoute(bot, goal, goal, Work.Walk);
    }
#endif
    // Every simulated item and grip belongs to this scene. Returning held items to the
    // floor here would recreate ground renderers while Unity is destroying the scene.
    void OnDestroy() { shop?.CloseScene(); }
}
#endif
