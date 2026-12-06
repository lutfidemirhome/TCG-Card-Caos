using System.Collections.Generic;
using UnityEngine;

// The observer interpolates between the positions received from a room member.
public sealed class CoopRemoteMotion
{
    public const float SendInterval = .1f;
    const float DisplayDelay = .16f;
    struct Sample
    {
        public Vector3 position;
        public Quaternion rotation;
        public float time;
    }

    readonly List<Sample> poses = new List<Sample>(8);
    uint lastSequence;
    float lastArrival, lastRender, displayTime;
    public bool Accepts(uint sequence) => poses.Count == 0 || unchecked((int)(sequence - lastSequence)) > 0;

    public void Receive(Transform body, Vector3 position, float yaw, float now, uint sequence)
    {
        if (!Accepts(sequence)) return;
        var pose = new Sample { position = position, rotation = Quaternion.Euler(0f, yaw, 0f), time = now };
        if (poses.Count == 0 || (position - poses[poses.Count - 1].position).sqrMagnitude > 16f)
        {
            poses.Clear();
            body.SetPositionAndRotation(position, pose.rotation);
            displayTime = now - DisplayDelay;
            lastRender = now;
        }
        else if (now - lastArrival > .6f)
        {
            // Ease out of a stalled connection from the last pose that was actually displayed.
            poses.Clear();
            displayTime = now - DisplayDelay;
            lastRender = now;
            poses.Add(new Sample { position = body.position, rotation = body.rotation, time = now - DisplayDelay });
        }
        else
        {
            float previous = poses[poses.Count - 1].time;
            uint intervals = unchecked(sequence - lastSequence);
            float expected = previous + SendInterval * intervals;
            // Preserve the spacing of packets delivered together. Gently follow a slower sender's clock.
            pose.time = Mathf.Max(previous + .01f, Mathf.Clamp(Mathf.Lerp(expected, now, .16f), now - .12f, now + .12f));
            if (poses.Count == 8) poses.RemoveAt(0);
        }
        poses.Add(pose);
        lastSequence = sequence;
        lastArrival = now;
    }

    public void Render(Transform body, float now)
    {
        if (poses.Count == 0) return;
        // When the buffer runs dry, pause its clock as well as the avatar. Resume
        // from the displayed position instead of jumping ahead by the duration of the outage.
        float available = Mathf.Min(now - DisplayDelay, poses[poses.Count - 1].time);
        displayTime = Mathf.MoveTowards(displayTime, Mathf.Max(displayTime, available), Mathf.Max(0f, now - lastRender) * 1.25f);
        lastRender = now;
        while (poses.Count > 1 && poses[1].time <= displayTime) poses.RemoveAt(0);
        var a = poses[0];
        var b = poses.Count > 1 ? poses[1] : a;
        float t = Mathf.InverseLerp(a.time, b.time, displayTime);
        body.SetPositionAndRotation(Vector3.Lerp(a.position, b.position, t), Quaternion.Slerp(a.rotation, b.rotation, t));
    }
}

// In the shop the avatar also carries the remote player's collision capsule.
[DefaultExecutionOrder(60)]
public sealed class CoopAvatarView : MonoBehaviour
{
    public const float ModelScale = 1.2f;
    const float TargetNameCapPixels = 14f;
    const float NameDistanceCompensation = .70f;
    const float NameGapPixels = 3f;
    static readonly List<CoopAvatarView> namedPlayers = new List<CoopAvatarView>(CoopSession.Capacity - 1);
    static Camera observer;
    public byte Appearance { get; private set; } = byte.MaxValue;
    CoopAvatarWardrobe dressing;
    public CoopWardrobe Wardrobe { get; private set; }
    public Transform Grip { get; private set; }
    public int ItemsHeld { get; set; }
    public bool RunEnabled { get; set; }
    public float WalkingSpeed { get; set; }
    public GameObject Model { get; private set; }
    Animator rig;
    CoopCardGrip cardGrip;
    internal float StackHalfDepth { get; set; }
    CoopFootPlacement footPlacement;
    TMPro.TextMeshPro nameplate;
    SpriteRenderer speakingIcon;
    Bounds nameGlyphs;
    Rect screenName;
    float nameCapHeight, liftedPixels;
    ulong namePlayerId;
    Transform upper, forearm, hand, head, spine, chest;
    Vector3 reachTarget;
    float reachStarted, reachUntil;
    float feet, walkSpeed, jogSpeed;
    bool walkingBackwards;
    Vector3 lastPosition, velocity;
    static readonly int Moving = Animator.StringToHash("Moving");
    static readonly int Cadence = Animator.StringToHash("Cadence");
    static readonly int Running = Animator.StringToHash("Running");
    static readonly int RunCadence = Animator.StringToHash("RunCadence");

    public void Configure(byte appearance, float feetOffset = 0, bool groundFeet = true, CoopWardrobe wardrobe = default)
    {
        if (!CoopAppearance.Valid(appearance) || !wardrobe.Valid) return;
        if (Model && Appearance == appearance)
        {
            if (!Wardrobe.Equals(wardrobe)) ApplyWardrobe(wardrobe);
            return;
        }
        dressing = null;
        Wardrobe = default;
        feet = feetOffset;
        var prefab = Resources.Load<GameObject>("Coop/Look" + appearance);
        if (!prefab) return;
        if (Model) { Model.SetActive(false); Destroy(Model); }
        Model = Instantiate(prefab, transform, false);
        Model.transform.localPosition = Vector3.up * feet;
        Model.transform.localScale = prefab.transform.localScale * ModelScale;
        if (groundFeet && CoopSession.InShop)
        {
            CoopActorCollision.ConfigureRemote(gameObject, feet);
            CoopActorCollision.ConfigureVisual(Model);
        }
        Appearance = appearance;
        rig = Model.GetComponentInChildren<Animator>();
        upper = forearm = hand = null;
        cardGrip = null;
        footPlacement = null;
        if (rig && rig.isHuman)
        {
            rig.applyRootMotion = false;
            upper = rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
            forearm = rig.GetBoneTransform(HumanBodyBones.RightLowerArm);
            hand = rig.GetBoneTransform(HumanBodyBones.RightHand);
            if (hand) cardGrip = new CoopCardGrip(rig, hand);
            head = rig.GetBoneTransform(HumanBodyBones.Head);
            spine = rig.GetBoneTransform(HumanBodyBones.Spine);
            chest = rig.GetBoneTransform(HumanBodyBones.Chest);
            var thigh = rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var knee = rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            var ankle = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
            float legLength = Vector3.Distance(thigh.position, knee.position) + Vector3.Distance(knee.position, ankle.position);
            // On the 0.789 m rig the planted foot travels 1.55 m/s at the clip's native rate.
            walkSpeed = (1.55f / .789f) * legLength;
            // The source jog covers 5.07 m in 77 frames at 30 Hz on 0.889 m legs.
            jogSpeed = (5.07f * 30f / (77f * .889f)) * legLength;
            // A join or wardrobe swap can render in the middle of a frame.
            // Evaluate idle before placing the grip and before installing foot IK.
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (rig.isActiveAndEnabled && rig.runtimeAnimatorController) rig.Update(0f);
            if (groundFeet)
                footPlacement = rig.gameObject.AddComponent<CoopFootPlacement>();
        }
        if (!Grip)
        {
            Grip = new GameObject("Card grip").transform;
            Grip.SetParent(transform, false);
        }
        lastPosition = transform.position;
        velocity = Vector3.zero;
        walkingBackwards = false;
        if (!wardrobe.Empty) ApplyWardrobe(wardrobe);
        PoseGrip();
    }

    void ApplyWardrobe(CoopWardrobe wardrobe)
    {
        dressing ??= new CoopAvatarWardrobe(rig, Appearance);
        dressing.Apply(wardrobe);
        Wardrobe = wardrobe;
    }

    void Update()
    {
        if (!rig || !rig.runtimeAnimatorController || walkSpeed <= 0f) return;
        float dt = Time.deltaTime;
        Vector3 displacement = transform.position - lastPosition;
        lastPosition = transform.position;
        displacement.y = 0f;
        if (dt <= 0f) return;
        // An interpolated Steam pose speeds up and slows down slightly between packets.
        // Filter velocity before using it as a clip clock or deciding which way to step.
        float warpDistance = Mathf.Max(1f, 12f * dt);
        if (displacement.sqrMagnitude > warpDistance * warpDistance)
            velocity = Vector3.zero;
        else
            velocity = Vector3.Lerp(velocity, displacement / dt, 1f - Mathf.Exp(-dt / .07f));

        float speed = velocity.magnitude;
        float bodyYaw = 0f;
        if (speed > .09f)
        {
            Vector3 direction = transform.InverseTransformDirection(velocity / speed);
            if (direction.z < -.3f) walkingBackwards = true;
            if (direction.z > .3f) walkingBackwards = false;
            if (walkingBackwards) direction = -direction;
            bodyYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        }
        bool reaching = Time.time < reachUntil;
        if (reaching)
        {
            Vector3 target = transform.InverseTransformDirection(reachTarget - transform.position);
            bodyYaw = target.x * target.x + target.z * target.z > .0025f
                ? Mathf.Atan2(target.x, target.z) * Mathf.Rad2Deg : 0f;
        }
        Model.transform.localRotation = Quaternion.RotateTowards(Model.transform.localRotation,
            Quaternion.Euler(0f, bodyYaw, 0f), (reaching ? 720f : 380f) * dt);
        rig.SetFloat(Moving, speed);
        // A room member advertises the actual unlocked run toggle. Speed alone
        // cannot distinguish a quick ordinary walk from a deliberate jog.
        rig.SetBool(Running, RunEnabled && WalkingSpeed > 0f && speed > WalkingSpeed * 1.05f);
        float strideScale = footPlacement ? footPlacement.StepLengthScale : 1f;
        float rate = Mathf.Clamp(speed / (walkSpeed * strideScale), .32f, 3.2f);
        rig.SetFloat(Cadence, walkingBackwards ? -rate : rate);
        float jogRate = Mathf.Clamp(speed / (jogSpeed * strideScale), .5f, 2.6f);
        rig.SetFloat(RunCadence, walkingBackwards ? -jogRate : jogRate);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetNameplates()
    {
        namedPlayers.Clear();
        observer = null;
    }

    void OnEnable()
    {
        if (nameplate) RegisterNameplate();
    }

    void OnDisable()
    {
        namedPlayers.Remove(this);
        liftedPixels = 0f;
        if (nameplate) nameplate.enabled = false;
        if (speakingIcon) speakingIcon.enabled = false;
    }

    void RegisterNameplate()
    {
        int index = 0;
        while (index < namedPlayers.Count && namedPlayers[index].namePlayerId < namePlayerId) index++;
        namedPlayers.Insert(index, this);
    }

    public void SetPlayerName(string name, Color color, ulong playerId)
    {
        if (!nameplate)
        {
            var tag = new GameObject("Player name");
            tag.transform.SetParent(transform, false);
            nameplate = tag.AddComponent<TMPro.TextMeshPro>();
            UiMenuFont.Apply(nameplate);
            nameplate.richText = false;
            nameplate.fontSize = 1.45f;
            nameplate.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            nameplate.overflowMode = TMPro.TextOverflowModes.Ellipsis;
            nameplate.alignment = TMPro.TextAlignmentOptions.Center;
            nameplate.rectTransform.sizeDelta = new Vector2(3.5f, .44f);
            // TMP's world-space font scale is one tenth of its point size.
            var face = nameplate.font.faceInfo;
            nameCapHeight = Mathf.Max(.001f, nameplate.fontSize * .1f * face.scale * face.capLine / face.pointSize);
            speakingIcon = new GameObject("Speaking icon").AddComponent<SpriteRenderer>();
            speakingIcon.transform.SetParent(tag.transform, false);
            speakingIcon.sprite = Resources.Load<Sprite>("UI/CoopMic");
            speakingIcon.enabled = false;
        }
        if (namePlayerId != playerId)
        {
            namedPlayers.Remove(this);
            namePlayerId = playerId;
            if (isActiveAndEnabled) RegisterNameplate();
            nameplate.transform.position = NamePosition();
        }
        string displayName = CoopSession.SingleLineName(name);
        if (nameplate.text != displayName)
        {
            nameplate.text = displayName;
            nameplate.ForceMeshUpdate(true);
            var info = nameplate.textInfo;
            nameGlyphs = default;
            bool first = true;
            for (int i = 0; i < info.characterCount; i++)
            {
                var glyph = info.characterInfo[i];
                if (!glyph.isVisible) continue;
                if (first) { nameGlyphs = new Bounds(glyph.bottomLeft, Vector3.zero); first = false; }
                nameGlyphs.Encapsulate(glyph.bottomLeft);
                nameGlyphs.Encapsulate(glyph.topRight);
            }
        }
        nameplate.color = color;
    }

    Vector3 NamePosition() => (head ? head.position : transform.TransformPoint(Vector3.up * (feet + 1.65f))) + Vector3.up * .29f;

    void LateUpdate()
    {
        PoseGrip();
        // Only the lowest registered peer schedules layout. Join, leave and name changes
        // update the list outside the frame loop. The local first-person player has no tag.
        if (namedPlayers.Count == 0 || namedPlayers[0] != this) return;
        if (!observer || !observer.isActiveAndEnabled || !observer.CompareTag("MainCamera")) observer = Camera.main;
        for (int i = 0; i < namedPlayers.Count; i++) namedPlayers[i].LayoutName(i);
    }

    void LayoutName(int index)
    {
        Vector3 anchor = NamePosition();
        Vector3 pixel = observer ? observer.WorldToScreenPoint(anchor) : Vector3.zero;
        nameplate.enabled = observer && pixel.z >= observer.nearClipPlane && pixel.z <= observer.farClipPlane;
        var voice = CoopSession.ShopRoster as ICoopVoiceSettings;
        speakingIcon.enabled = nameplate.enabled && voice?.VoiceEnabled == true && voice.IsSpeaking(namePlayerId);
        if (!nameplate.enabled)
        {
            liftedPixels = 0f;
            return;
        }

        float unitsPerPixel = 2f * (observer.orthographic ? 1f : pixel.z) /
            (Mathf.Abs(observer.projectionMatrix.m11) * Mathf.Max(1, observer.pixelHeight));
        // Help at conversational distance, then let the name shrink with its owner.
        float readableScale = Mathf.Max(1f, TargetNameCapPixels * unitsPerPixel / nameCapHeight);
        float scale = 1f + (readableScale - 1f) * NameDistanceCompensation;
        float headClearance = .5f * nameCapHeight * (scale - 1f);
        float pixelsPerGlyphUnit = scale / unitsPerPixel;
        Vector3 min = nameGlyphs.min * pixelsPerGlyphUnit;
        Vector3 size = nameGlyphs.size * pixelsPerGlyphUnit;
        if (speakingIcon.enabled && speakingIcon.sprite)
        {
            float diameter = nameCapHeight * 1.2f;
            float gap = nameCapHeight * .28f;
            float centerY = nameGlyphs.center.y;
            speakingIcon.transform.localPosition = new Vector3(nameGlyphs.max.x + gap + diameter * .5f, centerY, 0);
            speakingIcon.transform.localScale = Vector3.one * (diameter / speakingIcon.sprite.bounds.size.y);
            size.x += (gap + diameter) * pixelsPerGlyphUnit;
            float top = Mathf.Max(min.y + size.y, (centerY + diameter * .5f) * pixelsPerGlyphUnit);
            min.y = Mathf.Min(min.y, (centerY - diameter * .5f) * pixelsPerGlyphUnit);
            size.y = top - min.y;
        }
        var rect = new Rect(pixel.x + min.x, pixel.y + headClearance / unitsPerPixel + min.y, size.x, size.y);
        float baseY = rect.y;
        rect.y += Mathf.MoveTowards(liftedPixels, 0f, 180f * Time.unscaledDeltaTime);
        // Raising a name past one teammate may reach the other. Each pass clears
        // at least one rectangle. At room capacity there are only two earlier names.
        for (int pass = 0; pass < index; pass++)
        {
            float startY = rect.y;
            for (int i = 0; i < index; i++)
            {
                var earlier = namedPlayers[i];
                if (!earlier.nameplate.enabled) continue;
                var other = earlier.screenName;
                if (rect.xMin < other.xMax + NameGapPixels && rect.xMax + NameGapPixels > other.xMin &&
                    rect.yMin < other.yMax + NameGapPixels && rect.yMax + NameGapPixels > other.yMin)
                    rect.y = other.yMax + NameGapPixels;
            }
            if (rect.y == startY) break;
        }
        screenName = rect;
        liftedPixels = rect.y - baseY;
        // Keep the tag in the world at the actor's depth so shop walls still cover it.
        var tag = nameplate.transform;
        tag.localScale = Vector3.one * scale;
        tag.SetPositionAndRotation(anchor + observer.transform.up * (headClearance + liftedPixels * unitsPerPixel), observer.transform.rotation);
    }

    public void ReachFor(Vector3 position, float seconds)
    {
        reachTarget = position;
        reachStarted = Time.time;
        reachUntil = Time.time + seconds;
    }

    void PoseGrip()
    {
        if (!Grip) return;
        if (Time.time < reachUntil && upper && forearm && hand)
        {
            float blend = Mathf.SmoothStep(0, 1, Mathf.Min(Time.time - reachStarted, reachUntil - Time.time) * 7f);
            Vector3 forward = Model.transform.forward;
            Vector3 toward = Vector3.ProjectOnPlane(reachTarget - transform.position, Vector3.up);
            if (toward.sqrMagnitude > .0025f)
                blend *= Mathf.InverseLerp(0f, .75f, Vector3.Dot(forward, toward.normalized));
            if (spine && chest && reachTarget.y < spine.position.y)
                Aim(spine, chest, Vector3.Slerp((chest.position - spine.position).normalized,
                    Vector3.up + forward * .63f, blend));
            Aim(upper, forearm, Vector3.Lerp(forearm.position - upper.position, reachTarget - upper.position, blend));
            Aim(forearm, hand, Vector3.Lerp(hand.position - forearm.position, reachTarget - forearm.position, blend));
        }
        else if (ItemsHeld > 0 && upper && forearm && hand)
        {
            // Aim both segments every frame after humanoid animation has been evaluated.
            Aim(upper, forearm, transform.TransformDirection(new Vector3(.20f, -.85f, .35f)));
            Aim(forearm, hand, transform.TransformDirection(new Vector3(-.32f, .30f, .85f)));
        }
        if (ItemsHeld > 0 && cardGrip != null && cardGrip.Available)
        {
            cardGrip.Hold(Model.transform.rotation, StackHalfDepth, Grip);
            return;
        }
        Grip.position = hand ? hand.position + transform.forward * .045f : transform.TransformPoint(new Vector3(.26f, feet + 1.10f, .32f));
        Grip.rotation = transform.rotation;
    }

    static void Aim(Transform joint, Transform child, Vector3 direction)
    {
        Vector3 segment = child.position - joint.position;
        if (segment.sqrMagnitude > .00001f) joint.rotation = Quaternion.FromToRotation(segment, direction) * joint.rotation;
    }
}
