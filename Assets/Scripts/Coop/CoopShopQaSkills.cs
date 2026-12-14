#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public partial class CoopShopQaPlayer
{
    IEnumerator SharedShopSkills()
    {
        BeginPhase("shared skills in four copies of the shop");
        streamTransport = true;
        yield return EnterFullShop();
        var mover = localHand.GetComponent<FirstPersonController>();
        var spawn = mover.CaptureSaveState();
        mover.ToggleRun();
        Check(!mover.IsRunning && CardDimensions.MaxHandSize == 10, "fresh room starts with walking and ten hand slots");
        yield return WaitForPeers("skill-start");
        for (int index = 0; index < MinorSkillProgress.Count; index++)
        {
            int actor = index + 1;
            var key = FindObjectsByType<WorldMinorSkillKey>().Single(k => k.SkillIndex == index);
            var chest = FindObjectsByType<WorldMinorSkillChest>().Single(c => c.SkillIndex == index);
            if (peer == 1 && actor != 1) bodies[actor].position = key.transform.position;
            if (peer == actor) StandNear(key.transform.position);
            yield return WaitForPeers("at-key-" + index);
            if (peer == actor)
            {
                Check(net.RequestKeyPickup(key), "take key " + index);
                while (!MinorSkillProgress.HasKey(index)) yield return null;
                WriteMarker("holding-key-" + index);
            }
            while (!Exists("holding-key-" + index)) yield return null;
            Check(MinorSkillProgress.HasKey(index) == (actor == peer), "only the carrier owns the physical key");
            if (peer == 1 && actor != 1) bodies[actor].position = chest.transform.position;
            if (peer == actor) StandNear(chest.transform.position);
            yield return WaitForPeers("at-chest-" + index);
            if (peer == actor) Check(net.RequestKeyUse(chest), "open chest " + index);
            while (!MinorSkillProgress.IsUnlocked(index)) yield return null;
            yield return DismissSkillNotice();
            Check(!MinorSkillProgress.HasKey(index) && !mover.IsRunning && !mover.IsLongJumpInProgress,
                "unlock consumed key without moving any player");
            yield return WaitForPeers("opened-" + index);
        }
        Check(CardDimensions.MaxHandSize == 15, "all four unlocks seen, including +2 and +3");
        mover.enabled = false;
        mover.GetComponent<CharacterController>().enabled = true;
        mover.RestoreSaveState(spawn);
        for (int i = 0; i < 120 && !mover.GetComponent<CharacterController>().isGrounded; i++)
            mover.ApplyMoveInput(0, 0, 1f / 60f);
        for (int actor = 1; actor <= 2; actor++)
        {
            Vector3 origin = mover.transform.position;
            if (peer == actor)
            {
                mover.ToggleRun();
                Check(mover.IsRunning && Mathf.Abs(mover.CurrentMoveSpeed / mover.WalkingSpeed - 1.4f) < .001f, "own Shift toggles run");
                Check(mover.TryJump(), "own Space starts a grounded jump");
                for (int i = 0; i < 12; i++) mover.ApplyMoveInput(0, 1, 1f / 60f);
                Check(mover.IsLongJumpInProgress && mover.transform.position.y > origin.y + .5f, "local controller really leaves the floor");
                for (int i = 0; i < 8; i++) mover.ApplyMoveInput(0, 0, 1f / 60f);
                Check(!mover.TryJump(), "a late second press cannot boost the jump");
            }
            yield return WaitForPeers("jump-" + actor);
            if (peer != actor) Check(!mover.IsRunning && !mover.IsLongJumpInProgress && mover.transform.position == origin,
                "teammate stays still");
            if (actor == peer)
            {
                mover.ToggleRun();
                for (int i = 0; i < 200 && mover.IsLongJumpInProgress; i++) mover.ApplyMoveInput(0, 0, 1f / 60f);
                Check(!mover.IsRunning && !mover.IsLongJumpInProgress, "actor lands and turns off running");
            }
            yield return WaitForPeers("landed-" + actor);
        }
        Record("Four chests shared; host and guest independently ran, jumped and landed.");

        if (peer == 1)
        {
            SkillProgress.Restore(new SkillSaveRecord { version = 2,
                completedRows = Enumerable.Range(1, 6).Select(i => "qa-row-" + i).ToArray() });
        }
        while (SkillProgress.Points != SkillCatalog.Count) yield return null;
        yield return WaitForPeers("shared-points");
        for (int skill = 0; skill < SkillCatalog.Count; skill++)
        {
            int buyer = skill % 4 + 1;
            if (peer == buyer) Check(SkillProgress.Upgrade(skill), "panel upgrade " + skill);
            while (SkillProgress.Level(skill) != 1) yield return null;
            if (buyer != peer) yield return DismissSkillNotice();
            Check(SkillProgress.Points == SkillCatalog.Count - skill - 1, "one shared point per purchase");
            yield return WaitForPeers("bought-" + skill);
        }
        var hand = new List<WorldCard>();
        var layout = net.BotLayout;
        WorldCard[] fourthHand = null;
        if (peer == 1)
        {
            var groups = layout.Cards.Values.Where(c => !c.UsesPsaSlab && c.Definition && !c.IsInHand &&
                CardShelfSeries.TryGetSeriesId(c.Definition, out _)).GroupBy(c => {
                    CardShelfSeries.TryGetSeriesId(c.Definition, out string series);
                    return series;
                }).Where(g => g.Select(c => c.ShelfSlotNumber).Distinct().Count() >= 4)
                .OrderBy(g => g.Key, System.StringComparer.Ordinal).Take(4).ToArray();
            for (int actor = 1; actor <= 4; actor++)
            {
                var group = groups[actor - 1].OrderByDescending(c => c.ShelfSlotNumber).ToArray();
                var pair = new[] { group[0], group[group.Length - 1] };
                if (actor == 4) fourthHand = pair;
                else GiveSkillCards(actor, pair);
            }
        }
        bool HandSettled(int expected)
        {
            localHand.CopyHeldCards(hand);
            return !localHand.IsHandInputLocked && hand.Count == expected && hand.All(c => c && c.IsHeld);
        }
        while (!HandSettled(peer == 4 ? 0 : 2)) yield return null;
        yield return WaitForPeers("skill-hands");
        var controller = FindAnyObjectByType<CardSkillController>();
        foreach (CardSkill ability in new[] { CardSkill.ShelfGuide, CardSkill.Insight, CardSkill.Autoshelving, CardSkill.Sort, CardSkill.Assemble })
        {
            int skill = (int)ability;
            int actor = ability == CardSkill.Sort ? 1 : ability == CardSkill.Assemble ? 2 : 3;
            BeginPhase("personal use: " + ability, 25);
            if (ability == CardSkill.Sort)
            {
                if (peer == 1) GiveSkillCards(4, fourthHand);
                while (!HandSettled(2)) yield return null;
                yield return WaitForPeers("four-sortable-hands");
            }
            if (peer == actor && ability == CardSkill.Assemble) StartMeasuringAction("guest Assemble");
            if (peer == actor) Check(controller.Activate(skill), "hotbar use of " + ability);
            if (peer == actor)
                while (SkillProgress.Cooldown(skill) <= 0) yield return null;
            yield return WaitForPeers("actor-used-" + ability);
            if (peer != actor)
            {
                Check(SkillProgress.CanUse(skill) && !CardSkillController.EffectActive(ability), "teammate kept own timer and effect");
                if (ability == CardSkill.Assemble) Check(HandSettled(2), "teammate hand unchanged");
                yield return WaitForPeers("used-" + ability);
                continue;
            }
            Check(!controller.Activate(skill), "personal cooldown prevents a second use");
            if (ability == CardSkill.Sort)
            {
                localHand.CopyHeldCards(hand);
                Check(hand.Count == 2 && hand[0].ShelfSlotNumber < hand[1].ShelfSlotNumber, "both cards sorted in this hand");
            }
            else if (ability == CardSkill.Assemble)
            {
                while (!HandSettled(3)) yield return null;
                FinishMeasuringAction();
            }
            else Check(CardSkillController.EffectActive(ability), "timed effect active for this player");
            Record(ability + " applied on peer " + peer + " from peer " + actor);
            yield return WaitForPeers("used-" + ability);
        }

        BeginPhase("guest auto placement with the host skill idle", 30);
        if (peer == 2)
        {
            var selected = localHand.SelectedHeldCard;
            Check(selected && selected.IsHeld, "guest has an eligible card after Assemble");
            Check(controller.Activate((int)CardSkill.Autoshelving), "another guest can activate Autoshelving");
            while (!CardSkillController.EffectActive(CardSkill.Autoshelving)) yield return null;
            WriteMarker("guest-auto-card", PersistentId.Resolve(selected));
        }
        while (!Exists("guest-auto-card")) yield return null;
        var cardId = System.Guid.Parse(System.IO.File.ReadAllText(ResultPath("guest-auto-card")));
        var product = layout.Cards[cardId];
        var destination = layout.Slots.OrderBy(p => p.Key).First(p => p.Value.CanPlace(product) && p.Value.CanAutoshelve(product));
        if (peer == 2) StandNear(destination.Value.Position);
        else bodies[2].position = destination.Value.Position;
        yield return WaitForPeers("guest-auto-ready");
        if (peer == 1) Check(SkillProgress.CanUse((int)CardSkill.Autoshelving), "host has not activated Autoshelving");
        if (peer == 2)
        {
            var slot = layout.SlotIds.First(p => p.Value == destination.Key).Key;
            Check(net.RequestShelf(product, slot, autoshelving: true), "guest requests personal auto placement");
        }
        while (destination.Value.Occupant != product) yield return null;
        yield return WaitForPeers("guest-auto-placed");
        Record("Guest auto placement reached all four shops with the host skill idle.");
    }

    IEnumerator DismissSkillNotice()
    {
        while (!MinorSkillUnlockView.Instance.IsOpen) yield return null;
        MinorSkillUnlockView.Instance.Close();
        yield return null;
    }

    void GiveSkillCards(int actor, WorldCard[] pair)
    {
        foreach (var card in pair)
        {
            if (actor == peer)
            {
                StandNear(card.transform.position);
                Check(net.RequestPickup(card), "host hand fixture");
            }
            else
            {
                bodies[actor].position = card.transform.position;
                Check(net.BotAction((ulong)actor, CoopCardAction.Take, System.Guid.Parse(PersistentId.Resolve(card))), "guest hand fixture");
            }
        }
    }
}
#endif
