#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public partial class CoopShopQaPlayer
{
    IEnumerator VisibleRemoteHand()
    {
        BeginPhase("observer sees one to fifteen real cards, pickup and throw", 180);
        yield return Enter("coop");
        var bots = FindAnyObjectByType<CoopBotShop>();
        bots.enabled = false;
        var actors = bots.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>();
        foreach (var agent in actors) { agent.ResetPath(); agent.isStopped = true; }
        var actor = actors.Single(a => a.name == "Bot 1");
        var view = actor.GetComponent<CoopAvatarView>();
        var room = CoopShopCards.Active;
        Check(actor.isOnNavMesh, "bot standing on the shop floor");
        var feet = actor.transform.position;
        actor.transform.rotation = Quaternion.identity;
        var player = FindAnyObjectByType<FirstPersonController>();
        player.enabled = false;
        player.GetComponent<CharacterController>().enabled = false;
        var camera = Camera.main;
        var glasses = new Vector3(.80f, 1.28f, 1.55f);
        void Frame() {
            camera.transform.position = actor.transform.position + glasses;
            camera.transform.LookAt(view.Grip.position + Vector3.up * .07f);
        }
        IEnumerator Photo(string label)
        {
            Frame();
            // Let the grip, camera-facing nameplate and settled carry pose update before the capture.
            yield return null;
            yield return null;
            SaveBackgroundFrame(ResultPath(label + ".png"));
            // PNG encoding can take longer than a pickup. Start the next action on a fresh frame.
            yield return null;
            yield return null;
        }
        IEnumerator Detail(string label, Vector3 offset)
        {
            // Reframe from the settled hand after the last floor pickup ends.
            yield return new WaitForSeconds(.48f);
            camera.transform.position = view.Grip.position + offset;
            camera.transform.LookAt(view.Grip.position + Vector3.up * .055f);
            SaveBackgroundFrame(ResultPath(label + ".png"));
            yield return null;
        }
        var candidates = room.BotLayout.Cards.Where(c => room.BotCanFetch(c.Key)).ToArray();
        var cards = new List<KeyValuePair<Guid,WorldCard>>();
        cards.Add(candidates.First(c => c.Value.UsesPsaSlab && !c.Value.IsJapanesePsa));
        cards.Add(candidates.First(c => c.Value.UsesPsaSlab && c.Value.IsJapanesePsa));
        cards.Add(candidates.First(c => !c.Value.UsesPsaSlab && c.Value.Definition && c.Value.Definition.IsJapanese));
        cards.AddRange(candidates.Where(c => !c.Value.UsesPsaSlab && c.Value.Definition && !c.Value.Definition.IsJapanese).Take(13));
        Check(cards.Count == 16, "sixteen distinct floor cards");
        var minors = MinorSkillProgress.Capture();
        try
        {
            for (int i = 0; i < cards.Count; i++)
            {
                var pair = cards[i]; var card = pair.Value;
                var initial = feet + new Vector3(.25f, .01f, .65f);
                CoopCardFlights.ShowGround(card, initial, Quaternion.identity);
                if (i == 10)
                {
                    Check(CardDimensions.MaxHandSize == 10 && !room.BotAction(2, CoopCardAction.Take, pair.Key), "base capacity rejects eleven");
                    MinorSkillProgress.Restore(new MinorSkillSaveRecord { unlockedSkillsMask =
                        (1 << MinorSkillProgress.CapacityPlusTwo) | (1 << MinorSkillProgress.CapacityPlusThree) });
                }
                if (i == 15) { Check(!room.BotAction(2, CoopCardAction.Take, pair.Key), "even upgraded, reject sixteen"); break; }
                Check(room.BotAction(2, CoopCardAction.Take, pair.Key) && card.IsFlyingToHand, "real floor pickup starts in flight");
                Check(Vector3.Distance(card.transform.position, initial) < .12f, "flight begins at floor");
                bool passedMidpoint = false;
                var destination = view.Grip.position;
                var travel = destination - initial;
                float travelSquared = travel.sqrMagnitude;
                float maxDelta = 0;
                while (card.IsFlyingToHand)
                {
                    room.Tick();
                    float progress = Vector3.Dot(card.transform.position - initial, travel) / Mathf.Max(.001f, travelSquared);
                    if (progress > .12f && progress < .9f) passedMidpoint = true;
                    maxDelta = Mathf.Max(maxDelta, Time.deltaTime);
                    yield return null;
                }
                Check(passedMidpoint, $"observer saw card {i+1} between {initial} and {destination}, largest frame {maxDelta:F3}s");
                Check(view.ItemsHeld == i+1 && cards.Take(i+1).All(c => c.Value.IsInHand &&
                    c.Value.transform.parent && c.Value.transform.parent.GetComponent<CoopHeldAnchor>()), "observed fan count " + (i+1));
                if (i == 0 || i == 4 || i == 14)
                {
                    yield return Photo("hand-" + (i+1));
                    yield return Detail("grip-front-" + (i+1), new Vector3(.04f, .12f, .46f));
                    yield return Detail("grip-reverse-" + (i+1), new Vector3(.45f, .12f, -.17f));
                }
            }
            Check(cards.Take(15).Select(c => c.Value.transform.position).Distinct().Count() == 15, "each held card has a distinct pose");
            var fanWidth = Vector3.Distance(cards[0].Value.transform.position,cards[14].Value.transform.position);
            Check(fanWidth > .06f && fanWidth < .15f, "fan fits a palm: "+fanWidth);
            var last = cards[14];
            Vector3 release = last.Value.transform.position;
            Check(room.BotThrow(2,last.Key,actor.transform.forward * PlayerCardHand.Instance.ThrowSpeed), "normal player throw from the fan");
            Check(!last.Value.IsInHand && view.ItemsHeld == 14 && Vector3.Distance(last.Value.transform.position,release)<.15f,
                "exactly one card leaves at its visible pose");
            float farthest=0;
            for(int i=0;i<90;i++){room.Tick();farthest=Mathf.Max(farthest,Vector3.Distance(release,last.Value.transform.position));yield return new WaitForSecondsRealtime(.025f);}
            Check(farthest>.5f && last.Value.transform.position.y < release.y && cards.Take(14).All(c=>c.Value.IsInHand),"throw travels and other fourteen remain");
            yield return Photo("hand-14-after-throw");
            Record("10, 15, rejected 16, 14 after physical throw; 15 distinct grip poses; fan width=" + fanWidth.ToString("F3"));
        }
        finally { MinorSkillProgress.Restore(minors); }

        actor = actors.Single(a => a.name == "Bot 3");
        view = actor.GetComponent<CoopAvatarView>();
        actor.transform.rotation = Quaternion.identity;
        var prints = candidates.Where(c => !c.Value.UsesPsaSlab && room.BotCanFetch(c.Key)).Take(5).ToArray();
        for (int i = 0; i < prints.Length; i++)
        {
            var card = prints[i].Value;
            CoopCardFlights.ShowGround(card, actor.transform.position + Vector3.forward * .6f, Quaternion.identity);
            Check(room.BotAction(4, CoopCardAction.Take, prints[i].Key), "other character picks up loose print");
            while (card.IsFlyingToHand) { room.Tick(); yield return null; }
        }
        Check(view.ItemsHeld == 5, "five loose cards in second character's hand");
        yield return Detail("ordinary-front", new Vector3(.03f,.09f,.47f));
        yield return Detail("ordinary-reverse", new Vector3(.44f,.10f,-.18f));
        yield return Leave();
    }

    IEnumerator GalleryPassing()
    {
        BeginPhase("bot right of way and gallery shelf clearance", 160);
        yield return Enter("coop");
        var manager = FindAnyObjectByType<CoopBotShop>();
        manager.QaPrepareWalks();
        var area = FindAnyObjectByType<ShopDogArea>();
        var peers = manager.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>().OrderBy(a => a.name).ToArray();
        var playerSpeed = FindAnyObjectByType<FirstPersonController>().WalkingSpeed;
        var camera = Camera.main;
        var room = CoopShopCards.Active;
        for (int floor = 2; floor <= 4; floor++)
        {
            float y = ShopDecks[floor-1];
            var a = peers[1]; var b = peers[2];
            Vector3 start, end;
            if (floor == 2)
            {
                start = new Vector3(-5.72f,y,8.05f);
                end = new Vector3(-5.72f,ShopDecks[2],1.45f);
            }
            else
            {
                start = new Vector3(-8.12f,y,-5.3f);
                end = new Vector3(-8.12f,y,6.9f);
            }
            Check(area.TryApproach(start,1.3f,out start) && area.TryApproach(end,1.3f,out end), "both aisle endpoints");
            Check(a.Warp(start) && b.Warp(end), "place peers on walkway");
            a.transform.position=a.nextPosition; b.transform.position=b.nextPosition;
            Vector3 line = Vector3.ProjectOnPlane(end-start,Vector3.up).normalized;
            a.transform.rotation=Quaternion.LookRotation(line); b.transform.rotation=Quaternion.LookRotation(-line);
            Check(manager.QaWalk(3,end) && manager.QaWalk(4,start),"opposed walking tasks");
            float min=100, startTime=Time.time, distance=0, duration=0;
            int yields=manager.QaPasses;
            while ((a.transform.position-end).sqrMagnitude>.16f || (b.transform.position-start).sqrMagnitude>.16f)
            {
                var p=a.transform.position;
                yield return null;
                var delta=a.transform.position-p;
                min=Mathf.Min(min,Vector3.ProjectOnPlane(a.transform.position-b.transform.position,Vector3.up).magnitude);
                float walked=Vector3.Dot(a.transform.position-start,line);
                if(floor>2 && walked>1f && walked<3.5f && Time.deltaTime>0){distance+=delta.magnitude;duration+=Time.deltaTime;}
                Check(Time.time-startTime<26f, $"pass stalled floor {floor}, {a.transform.position:F2} toward {end:F2} ({a.hasPath}/{a.isStopped}), {b.transform.position:F2} toward {start:F2} ({b.hasPath}/{b.isStopped}), yields {manager.QaPasses-yields}");
            }
            Check(manager.QaPasses>yields && min>.57f,"separate bodies and a yielding peer on floor "+floor+" minimum="+min);
            if(floor>2)
            {
                Check(duration>0 && Mathf.Abs(distance/duration-playerSpeed)<playerSpeed*.15f, "measured pace "+distance/duration+" vs "+playerSpeed);
                var cards=room.BotLayout.Cards.Values.Where(c=>c.transform.parent && c.transform.parent.name.StartsWith(floor==3?"Third-floor":"Fourth-floor",StringComparison.Ordinal)).ToArray();
                Check(cards.Length==(floor==3?889:884),"upper gallery physical card count");
                foreach(var group in cards.Where(c=>c.transform.position.x < -9 || c.transform.position.x > 13.14f || c.transform.position.z>8.94f))
                {
                    var t=group.transform.position;
                    Check(area.TryApproach(t,1.6f,out var near) && Mathf.Abs(near.y-t.y)<.28f && Vector3.Distance(near,t)<1.7f,"reachable floor card "+group.name);
                }
                camera.transform.position=new Vector3(-8.10f,y+1.55f,-2.9f);
                camera.transform.LookAt(new Vector3(-8.85f,y+.20f,1.4f));
                yield return null;
                SaveBackgroundFrame(ResultPath("shelf-fronts-"+floor+".png"));
            }
            Record($"floor {floor}, closest {min:F2} m, elapsed {Time.time-startTime:F1} s, yields {manager.QaPasses-yields}, straight pace {(duration>0?distance/duration:0):F2} vs player {playerSpeed:F2}");
        }
        var pack = FindObjectsByType<WorldBoosterPack>().First(p => p.State == WorldBoosterPack.PackState.World && p.transform.position.y < 1);
        Check(room.BotLayout.PackId(pack,out var packId) && area.TryApproach(pack.transform.position,1.65f,out var stand) &&
            peers[2].Warp(stand), "bot starts near a sealed pack");
        peers[2].transform.position = peers[2].nextPosition;
        Check(manager.QaFetchPack(4,packId),"bot chooses a pack with ordinary pickup rules");
        yield return AwaitShopAction(()=>manager.QaReadingPack(4),"bot opens pack");
        float reading = Time.time;
        int opened = manager.PacksOpened;
        yield return AwaitShopAction(()=>manager.PacksOpened>opened,"bot collects after reveal");
        float expected = PackOpenSequence.TimeUntilCollect(PlayerCardHand.Instance, CardDimensions.CardsPerBoosterPack);
        Check(Time.time-reading >= expected-.12f, "bot waits through the same reveal as a player");
        Record($"bot waited {Time.time-reading:F2} s before collecting five pack cards");
        yield return Leave();
    }

    IEnumerator RenderedTour()
    {
        BeginPhase("four-floor rendered walk with three bots", 420);
        yield return Enter("coop");
        var player = FindAnyObjectByType<FirstPersonController>();
        var controller = player.GetComponent<CharacterController>();
        var camera = Camera.main;
        player.enabled = false;
        controller.enabled = false;
        player.transform.SetPositionAndRotation(new Vector3(2.18f, .13f, -5f), Quaternion.identity);
        controller.enabled = true;
        Physics.SyncTransforms();

        var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
        var render = new RenderPipeline.StandardRequest { destination = target };
        var samples = new List<double>(2048);
        string report = ResultPath("rendered-tour.csv");
        File.WriteAllText(report, "section,samples,p50_ms,p95_ms,p99_ms,max_ms\n");
        string stalls = ResultPath("slow-frames.csv");
        File.WriteAllText(stalls, "section,frame_ms,before_draw_ms,submit_ms,gpu_wait_ms,collections\n");
        string sectionName = "warmup";
        int collections = GC.CollectionCount(0);
        double previous = Time.realtimeSinceStartupAsDouble;
        void Draw()
        {
            // Batch players skip the automatic render loop. Draw the actual gameplay
            // camera and wait for one pixel so the timings include completed GPU work.
            double beforeDraw = Time.realtimeSinceStartupAsDouble;
            RenderPipeline.SubmitRenderRequest(camera, render);
            double submitted = Time.realtimeSinceStartupAsDouble;
            var completion = AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1);
            completion.WaitForCompletion();
            Check(!completion.hasError, "could not complete rendered frame");
            double now = Time.realtimeSinceStartupAsDouble;
            double elapsed = (now - previous) * 1000d;
            samples.Add(elapsed);
            int count = GC.CollectionCount(0);
            if (elapsed >= 32d)
                File.AppendAllText(stalls, FormattableString.Invariant($"{sectionName},{elapsed:F2},{(beforeDraw-previous)*1000:F2},{(submitted-beforeDraw)*1000:F2},{(now-submitted)*1000:F2},{count-collections}\n"));
            collections = count;
            previous = now;
        }
        void BeginSection(string name) { sectionName = name; samples.Clear(); previous = Time.realtimeSinceStartupAsDouble; }
        void Report(string section)
        {
            Check(samples.Count >= 5, "insufficient rendered samples for " + section);
            samples.Sort();
            int end = samples.Count - 1;
            File.AppendAllText(report, FormattableString.Invariant($"{section},{samples.Count},{samples[end/2]:F2},{samples[end*95/100]:F2},{samples[end*99/100]:F2},{samples[end]:F2}\n"));
        }
        IEnumerator Walk(float x, float z, float height, string section)
        {
            BeginSection(section);
            var goal = new Vector2(x, z);
            while (true)
            {
                var pos = player.transform.position;
                var delta = goal - new Vector2(pos.x, pos.z);
                if (delta.magnitude <= .08f) break;
                var direction = new Vector3(delta.x, 0, delta.y).normalized;
                camera.transform.rotation = Quaternion.LookRotation(direction);
                var input = player.transform.InverseTransformDirection(direction);
                player.ApplyMoveInput(input.x, input.z, Mathf.Clamp(Time.unscaledDeltaTime, .001f, 1f/30f));
                Draw();
                yield return null;
            }
            for (int i=0;i<15;i++) { player.ApplyMoveInput(0,0,1f/90f); Draw(); yield return null; }
            Check(Mathf.Abs(controller.bounds.min.y-height)<.22f, "walking height at " + section);
            Report(section);
        }
        try
        {
            for (int i=0;i<45;i++) { Draw(); yield return null; }
            Report("warmup");
            yield return Walk(2.18f, 1.68f, ShopDecks[0], "ground");
            yield return Walk(2.18f, 8.05f, ShopDecks[1], "central-stair");
            yield return Walk(-5.72f, 8.05f, ShopDecks[1], "second");
            yield return Walk(-5.72f, 1.45f, ShopDecks[2], "west-stair-to-third");
            yield return Walk(-8.1f, 1.45f, ShopDecks[2], "third-landing");
            yield return Walk(-8.1f, 8.15f, ShopDecks[2], "third");
            yield return Walk(9.82f, 8.15f, ShopDecks[2], "third-crossing");
            yield return Walk(9.82f, 1.45f, ShopDecks[3], "east-stair-to-fourth");
            yield return Walk(12.4f, 1.45f, ShopDecks[3], "fourth-landing");
            yield return Walk(12.4f, -8f, ShopDecks[3], "fourth");
            var hand = PlayerCardHand.Instance;
            var booster = FindObjectsByType<WorldBoosterPack>().First(p => !p.IsHeld && p.PackSet == PackCardSet.Japanese);
            StandNear(booster.transform.position);
            Check(hand.TryPickupPack(booster), "take booster for render sample");
            while (!booster.IsHeld) { Draw(); yield return null; }
            StandNear(UpperSpot(4));
            BeginSection("pack-reveal");
            Check(hand.TryOpenHeldPackFromInput(), "start rendered pack reveal");
            while (!hand.IsAwaitingRevealCollect) { Draw(); yield return null; }
            Report("pack-reveal");
            BeginSection("five-card-collection");
            hand.RequestRevealCollect();
            while (hand.IsOpeningPack) { Draw(); yield return null; }
            Report("five-card-collection");
        }
        finally { RenderTexture.ReleaseTemporary(target); }
        yield return Leave();
    }
}
#endif
