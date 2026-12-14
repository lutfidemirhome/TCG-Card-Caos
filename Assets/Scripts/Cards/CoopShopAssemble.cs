using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CoopShopCards
{
    readonly List<WorldCard> assembleAlternatives = new List<WorldCard>();

    internal bool RequestAssemblePickup(WorldCard card, WorldCard selected)
    {
        if (localAssembleRun == 0 || !card || !selected || !layout.CardIds.TryGetValue(card, out Guid id)
            || !layout.CardIds.TryGetValue(selected, out Guid anchor)) return false;
        return Request(new CoopCardMessage { Action = CoopCardAction.AssemblePickup, Card = id, Slot = anchor, SkillRun = localAssembleRun });
    }

    int LocalAssembleSequence(CoopCardMessage change)
    {
        if (change.Action != CoopCardAction.Held || change.Actor != local || change.SkillRun == 0) return -1;
        // A competing hand may have claimed the original target. The substitute carries
        // that request so it frees the original local reservation before arrival.
        if (pending.TryGetValue(change.Slot, out var request) && request.Action == CoopCardAction.AssemblePickup &&
            request.SkillRun == change.SkillRun && request.Request == change.Request) ClearPending(change.Slot);
        return change.PhysicalPose;
    }

    bool TryAssemblePickup(ulong actor, CoopCardMessage request, CoopCardMessage previous)
    {
        if (!skillLeases.TryGetValue((actor, (int)CardSkill.Assemble), out var hand)
            || request.SkillRun != hand.Grant.SkillRun || hand.Taken >= SkillCatalog.Effect((int)CardSkill.Assemble, hand.Level) || request.Card == request.Slot
            || hand.Anchor != Guid.Empty && hand.Anchor != request.Slot
            || !states.TryGetValue(request.Slot, out var anchor) || anchor.Action != CoopCardAction.Held || anchor.Actor != actor
            || !layout.Cards.TryGetValue(request.Slot, out WorldCard selected)
            || !layout.Cards.TryGetValue(request.Card, out WorldCard card) || !CardSkillController.SameSkillGroup(selected, card)
            || HeldCount(actor) >= CardDimensions.MaxHandSize || hand.CollectedRequests?.Contains(request.Card) == true)
            return false;

        if (previous.Action == CoopCardAction.Held && previous.SkillRun != 0 && previous.Actor != actor && previous.Revision > hand.StartRevision)
            card = NearestAssembleAlternative(selected, playerBody(actor));
        else if (previous.Revision != 0 && previous.Action != CoopCardAction.Ground && previous.Action != CoopCardAction.Flight)
            return false;
        if (!IsAssembleTarget(card)) return false;

        hand.Anchor = anchor.Card;
        (hand.CollectedRequests ??= new HashSet<Guid>()).Add(request.Card);
        hand.Taken++;
        Commit(new CoopCardMessage { Action = CoopCardAction.Held, Actor = actor, Card = layout.CardIds[card], Slot = request.Card,
            SkillRun = hand.Grant.SkillRun, Request = request.Request, PhysicalPose = (byte)(hand.Taken - 1),
            Position = card.transform.position, Rotation = card.transform.rotation });
        return true;
    }

    static bool IsAssembleTarget(WorldCard card) => card && card.gameObject.activeInHierarchy && !card.IsInHand &&
        !card.IsPackReveal && !card.IsFlyingToShelf && !card.IsShelfRowCompleteLocked && CardGroundStack.ContainsSkillCard(card) &&
        !card.GetComponentInParent<CardShelfSlot>() && !card.GetComponentInParent<PsaCabinetSlot>();

    WorldCard NearestAssembleAlternative(WorldCard selected, Transform body)
    {
        if (!body) return null;
        Vector3 origin = body.position;
        float best = float.PositiveInfinity;
        WorldCard nearest = null;
        CardGroundStack.CopyCardsForSkill(assembleAlternatives);
        foreach (WorldCard candidate in assembleAlternatives)
        {
            if (!candidate || !layout.CardIds.TryGetValue(candidate, out Guid id)) continue;
            float distance = (candidate.transform.position - origin).sqrMagnitude;
            if (distance >= best || !CardSkillController.SameSkillGroup(selected, candidate) || !IsAssembleTarget(candidate)) continue;
            if (states.TryGetValue(id, out var state) && state.Action != CoopCardAction.Ground && state.Action != CoopCardAction.Flight) continue;
            best = distance;
            nearest = candidate;
        }
        assembleAlternatives.Clear();
        return nearest;
    }
}
