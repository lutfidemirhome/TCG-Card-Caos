using UnityEngine;

// The authoritative card stays outside the avatar hierarchy so a disconnect can drop it safely.
[DefaultExecutionOrder(90)]
public sealed class CoopHeldAnchor : MonoBehaviour
{
    // The shop's enlarged ground models use a hand-sized scale on remote avatars.
    public static float HeldScale => .16f / Mathf.Max(.01f, CardDimensions.Height);
    // The same bottom-pivot fan used by the first-person hand, scaled to the avatar's palm.
    static readonly HandFanLayoutSettings Fan = new HandFanLayoutSettings
    {
        HeldScale = HeldScale, CardPitchDegrees = 13f, MinFanAngle = 12f, MaxFanAngle = 64f,
        FanAngleHardCap = 64f, FanAngleRampCardSpan = 13f, Radius = .048f, CardDepthStep = .0028f
    };
    HandCardPose pose = new HandCardPose { LocalRotation = Quaternion.identity };
    Transform owner;
    public void SetFanSlot(int index, int count)
    {
        pose = HandFanLayout.GetPose(index, count, Fan, false);
        UpdateAnchor();
    }
    CoopAvatarView view;
    WorldCard flyingCard;
    WorldBoosterPack flyingPack;
    public void Track(WorldCard card) => flyingCard = card;
    public void Track(WorldBoosterPack pack) => flyingPack = pack;
    public static CoopHeldAnchor Create(string label)
    {
        return new GameObject(label).AddComponent<CoopHeldAnchor>();
    }

    public void Follow(Transform body)
    {
        if (owner == body && gameObject.activeSelf == (body != null)) return;
        if (view) view.ItemsHeld--;
        owner = body;
        view = body ? body.GetComponent<CoopAvatarView>() : null;
        if (view) view.ItemsHeld++;
        gameObject.SetActive(body != null);
        UpdateAnchor();
    }

    void UpdateAnchor()
    {
        if (!owner) return;
        var palm = view && view.Grip ? view.Grip.position : owner.TransformPoint(new Vector3(.35f, 1.1f, .3f));
        transform.SetPositionAndRotation(palm + owner.rotation * pose.LocalPosition, owner.rotation * pose.LocalRotation);
    }

    void LateUpdate()
    {
        UpdateAnchor();
        if (flyingCard && flyingCard.IsFlyingToHand)
            flyingCard.UpdatePickupFlight(transform.position, transform.rotation);
        else flyingCard = null;
        if (flyingPack && flyingPack.State == WorldBoosterPack.PackState.FlyingToHand)
            flyingPack.UpdatePickupFlight(transform.position, transform.rotation);
        else flyingPack = null;
    }

    void OnDestroy() { if (view) view.ItemsHeld--; }
}
