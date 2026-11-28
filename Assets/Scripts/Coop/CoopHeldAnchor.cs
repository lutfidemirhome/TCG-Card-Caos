using UnityEngine;

// The authoritative card stays outside the avatar hierarchy so a disconnect can drop it safely.
[DefaultExecutionOrder(90)]
public sealed class CoopHeldAnchor : MonoBehaviour
{
    // The shop's enlarged ground models use a hand-sized scale on remote avatars.
    public static float HeldScale => .16f / Mathf.Max(.01f, CardDimensions.Height);
    Transform owner;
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
        LateUpdate();
    }

    void LateUpdate()
    {
        if (view && view.Grip) transform.SetPositionAndRotation(view.Grip.position, view.Grip.rotation);
        else if (owner) transform.SetPositionAndRotation(owner.TransformPoint(new Vector3(.35f, 1.1f, .3f)), owner.rotation);
        if (flyingCard && flyingCard.IsFlyingToHand)
            flyingCard.UpdatePickupFlight(transform.position, transform.rotation * Quaternion.Euler(0, 165, -12));
        else flyingCard = null;
        if (flyingPack && flyingPack.State == WorldBoosterPack.PackState.FlyingToHand)
            flyingPack.UpdatePickupFlight(transform.position, transform.rotation * Quaternion.Euler(0, 165, -12));
        else flyingPack = null;
    }

    void OnDestroy() { if (view) view.ItemsHeld--; }
}
