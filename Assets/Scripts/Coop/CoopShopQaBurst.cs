#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public partial class CoopShopQaPlayer
{
    readonly List<float> actionFrames = new List<float>(512);
    string measuredAction;
    float actionStarted;

    void StartMeasuringAction(string name)
    {
        measuredAction = name;
        actionFrames.Clear();
        actionStarted = Time.realtimeSinceStartup;
    }

    void LateUpdate()
    {
        if (measuredAction != null) actionFrames.Add(Time.unscaledDeltaTime * 1000f);
    }

    void FinishMeasuringAction()
    {
        if (actionFrames.Count > 0)
        {
            actionFrames.Sort();
            int last = actionFrames.Count - 1;
            Record($"{measuredAction}: seconds={Time.realtimeSinceStartup - actionStarted:F3} frames={last+1} median={actionFrames[last / 2]:F2} p95={actionFrames[last * 95 / 100]:F2} p99={actionFrames[last * 99 / 100]:F2} max={actionFrames[last]:F2} over50={actionFrames.Count(f => f > 50f)}");
        }
        measuredAction = null;
    }

    // Same camera, same room and real Q entry point for both hands of ten.
    IEnumerator GuestBurst()
    {
        BeginPhase("guest rapid throws with four peers", 240);
        streamTransport = true;
        yield return EnterFullShop();
        var layout = net.BotLayout;
        var loose = layout.Cards.OrderBy(p => p.Key).Where(p => !p.Value.IsInHand && !p.Value.HasActivePhysics
            && !p.Value.GetComponentInParent<CardShelfSlot>() && !p.Value.GetComponentInParent<PsaCabinetSlot>()).ToArray();
        var prints = loose.Where(p => !p.Value.UsesPsaSlab && p.Value.Definition && !p.Value.Definition.IsJapanese).Take(5)
            .Concat(loose.Where(p => !p.Value.UsesPsaSlab && p.Value.Definition && p.Value.Definition.IsJapanese).Take(5))
            .Concat(loose.Where(p => p.Value.UsesPsaSlab && !p.Value.IsJapanesePsa).Take(5))
            .Concat(loose.Where(p => p.Value.IsJapanesePsa).Take(5)).ToArray();
        Check(prints.Length == 20, "five each of Japanese and English grades and loose prints");
        var states = (Dictionary<Guid, CoopCardMessage>)typeof(CoopShopCards).GetField("states", PrivateInstance).GetValue(net);
        var frames = new List<float>(4096);
        var stand = FindAnyObjectByType<ShopDogArea>().SpawnPoint;
        var viewpoint = new ShopViewpoint { feet = stand, target = stand + Vector3.up + Vector3.forward * 3f };
        for (int batch = 0; batch < 2; batch++)
        {
            var ten = prints.Skip(batch * 10).Take(10).ToArray();
            yield return WaitForPeers("burst-start-" + batch);
            if (peer == 1)
            {
                foreach (var pair in ten)
                {
                    bodies[2].position = pair.Value.transform.position;
                    Check(net.BotAction(2, CoopCardAction.Take, pair.Key), "give guest card");
                }
                bodies[2].position = stand;
            }
            if (peer == 2)
            {
                while (!ten.All(p => p.Value.IsHeld)) { DismissCabinetHelp(); yield return null; }
                viewpoint.Apply();
            }
            yield return WaitForPeers("burst-armed-" + batch);
            if (peer == 2)
            {
                for (int i = 0; i < ten.Length; i++)
                {
                    Check(localHand.TryDropSelectedCard(), "guest Q " + i);
                    float nextPress = Time.realtimeSinceStartup + .07f;
                    do
                    {
                        yield return null;
                        frames.Add(Time.unscaledDeltaTime * 1000f);
                    } while (Time.realtimeSinceStartup < nextPress);
                }
            }
            while (!ten.All(p => states.TryGetValue(p.Key, out var m) && m.Action == CoopCardAction.Ground))
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
            }
            foreach (var p in ten)
                Check(!p.Value.IsInHand && Vector3.Distance(p.Value.transform.position, states[p.Key].Position) < .22f,
                    "guest throws reach committed landing on every peer");
        }
        yield return WaitForPeers("burst-landed-on-all-peers");
        frames.Sort();
        if (frames.Count != 0)
            Record($"guest-burst frame ms: n={frames.Count} median={frames[frames.Count / 2]:F2} p95={frames[(frames.Count - 1) * 95 / 100]:F2} p99={frames[(frames.Count - 1) * 99 / 100]:F2} max={frames[frames.Count-1]:F2} over50={frames.Count(f => f > 50f)}");
    }
}
#endif
