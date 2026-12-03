using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(RawImage))]
public sealed class CoopAvatarPreview : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    GameObject stage;
    CoopAvatarView view;
    Transform orbit;
    RawImage image;
    Camera portrait;
    MeshRenderer studioFloorRenderer;
    Material studioFloor;
    Material previewMaterial;
    RenderTexture target;
    readonly Vector3[] corners = new Vector3[4];
    float nextFrame, yaw;
    bool dragging;
    const int Layer = 31;
    const float FocusDuration = .28f;
    const float CameraDistance = 10f;
    Vector3 feet, shoeCenter, hips, head, cameraCenter;
    (Vector3 center, float halfHeight) startFrame, goalFrame;
    float focusStarted;
    bool movingCamera;
    public bool IsAdjustingFrame => movingCamera;

    public void Show(byte appearance, CoopWardrobe wardrobe = default, CoopStyleSlot? focus = null)
    {
        if (!stage)
        {
            stage = new GameObject("Wardrobe studio");
            stage.transform.position = new Vector3(0, -256, 0);
            image = GetComponent<RawImage>();
            previewMaterial = new Material(Resources.Load<Shader>("Coop/AlbumPortrait"));
            image.material = previewMaterial;
            var actor = new GameObject("Model");
            actor.transform.SetParent(stage.transform, false);
            actor.transform.localRotation = Quaternion.Euler(0, 160, 0);
            view = actor.AddComponent<CoopAvatarView>();
            // The wardrobe only needs the model and its idle Animator. Movement, item
            // grips and gameplay facing are updated exclusively by in-shop avatars.
            view.enabled = false;
            orbit = new GameObject("Portrait orbit").transform;
            orbit.SetParent(stage.transform, false);
            var cameraObject = new GameObject("Portrait camera");
            cameraObject.transform.SetParent(orbit, false);
            cameraObject.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
            portrait = cameraObject.AddComponent<Camera>();
            portrait.orthographic = true;
            portrait.orthographicSize = 1.08f;
            portrait.nearClipPlane = .1f;
            portrait.farClipPlane = 30f;
            portrait.clearFlags = CameraClearFlags.SolidColor;
            portrait.backgroundColor = new Color32(2, 35, 73, 255);
            portrait.cullingMask = 1 << Layer;
            portrait.allowHDR = false;
            portrait.allowMSAA = true;
            portrait.enabled = false;
            var lamp = new GameObject("Portrait light");
            lamp.transform.SetParent(orbit, false);
            lamp.transform.localPosition = new Vector3(-.9f, 2.1f, -1.4f);
            var light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 5;
            light.intensity = 3.5f;
            light.cullingMask = 1 << Layer;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            floor.name = "Studio floor";
            floor.layer = Layer;
            floor.transform.SetParent(stage.transform, false);
            floor.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            floor.transform.localScale = new Vector3(2.4f, 2.4f, 1f);
            var collider = floor.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            studioFloorRenderer = floor.GetComponent<MeshRenderer>();
            studioFloorRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            studioFloorRenderer.receiveShadows = false;
            studioFloor = new Material(Resources.Load<Shader>("Coop/WardrobeFloor"));
            studioFloorRenderer.sharedMaterial = studioFloor;
        }
        bool newRig = view.Appearance != appearance || !view.Model;
        if (newRig || !view.Wardrobe.Equals(wardrobe))
        {
            view.Configure(appearance, groundFeet: false, wardrobe: wardrobe);
            if (!view.Model) return;
            foreach (var part in view.Model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layer;
        }
        if (newRig)
        {
            var rig = view.Model.GetComponent<Animator>();
            rig.updateMode = AnimatorUpdateMode.UnscaledTime;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // Sample once so idle breathing and consecutive swatch clicks do not move the camera.
            Vector3 Bone(HumanBodyBones bone) => stage.transform.InverseTransformPoint(rig.GetBoneTransform(bone).position);
            feet = (Bone(HumanBodyBones.LeftFoot) + Bone(HumanBodyBones.RightFoot)) * .5f;
            var leftToe = rig.GetBoneTransform(HumanBodyBones.LeftToes);
            var rightToe = rig.GetBoneTransform(HumanBodyBones.RightToes);
            shoeCenter = leftToe && rightToe
                ? Vector3.Lerp(feet, stage.transform.InverseTransformPoint((leftToe.position + rightToe.position) * .5f), .6f)
                : feet;
            hips = Bone(HumanBodyBones.Hips);
            head = Bone(HumanBodyBones.Head);
            // Centre the floor shading on the orbit axis at every viewing angle.
            studioFloorRenderer.transform.localPosition = new Vector3(feet.x, 0f, feet.z);
        }
        SetFocus(focus);
        Refresh();
    }

    (Vector3 center, float halfHeight) FrameFor(CoopStyleSlot? slot)
    {
        float height = head.y - feet.y;
        Vector3 up = Vector3.up * height;
        switch (slot)
        {
            case CoopStyleSlot.Eyes:
            case CoopStyleSlot.Glasses:
            case CoopStyleSlot.GlassesColor:
                return (head + up * .075f, height * .145f);
            case CoopStyleSlot.Face:
            case CoopStyleSlot.Skin:
                return (head + up * .045f, height * .21f);
            case CoopStyleSlot.Hair:
            case CoopStyleSlot.HairColor:
            case CoopStyleSlot.Hat:
            case CoopStyleSlot.HatColor:
                return (head, height * .285f);
            case CoopStyleSlot.Scarf:
            case CoopStyleSlot.ScarfColor:
                return (head - up * .085f, height * .275f);
            case CoopStyleSlot.Top:
            case CoopStyleSlot.TopColor:
                return (Vector3.Lerp(hips, head, .38f), height * .43f);
            case CoopStyleSlot.Bottom:
            case CoopStyleSlot.BottomColor:
                return (Vector3.Lerp(feet, hips, .54f), height * .415f);
            case CoopStyleSlot.Shoes:
            case CoopStyleSlot.ShoeColor:
                // Include the soles and their contact patch from either side of the orbit.
                return (shoeCenter + up * .055f, height * .30f);
            default: // Full outfits and the preset screen.
                return (new Vector3(feet.x, .79f * view.Model.transform.localScale.y, feet.z), 1.08f);
        }
    }

    public void ShowPortrait(byte appearance, CoopWardrobe wardrobe)
    {
        Show(appearance, wardrobe);
        if (!view.Model) return;
        movingCamera = false;
        studioFloorRenderer.enabled = false;
        float height = head.y - feet.y;
        PlaceCamera(Vector3.Lerp(hips, head, .53f), height * .39f);
    }

    void SetFocus(CoopStyleSlot? slot)
    {
        var next = FrameFor(slot);
        if (next.center == goalFrame.center && Mathf.Approximately(next.halfHeight, goalFrame.halfHeight)) return;
        bool first = goalFrame.halfHeight == 0f;
        goalFrame = next;
        if (first)
        {
            PlaceCamera(next.center, next.halfHeight);
            return;
        }
        startFrame = (cameraCenter, portrait.orthographicSize);
        focusStarted = Time.unscaledTime;
        movingCamera = true;
    }

    void PlaceCamera(Vector3 center, float halfHeight)
    {
        // Keep the orbit upright at every zoom and the studio light at its original height.
        cameraCenter = center;
        orbit.localPosition = new Vector3(feet.x, 0f, feet.z);
        portrait.transform.localPosition = center - orbit.localPosition
            + portrait.transform.localRotation * (Vector3.back * CameraDistance);
        portrait.orthographicSize = halfHeight;
    }

    void Refresh() { nextFrame = 0; }
    void LateUpdate()
    {
        if (!portrait) return;
        float now = Time.unscaledTime;
        portrait.enabled = dragging || now >= nextFrame;
        if (!portrait.enabled) return;
        if (movingCamera)
        {
            float progress = Mathf.Clamp01((now - focusStarted) / FocusDuration);
            float eased = Mathf.SmoothStep(0f, 1f, progress);
            PlaceCamera(Vector3.Lerp(startFrame.center, goalFrame.center, eased),
                Mathf.Lerp(startFrame.halfHeight, goalFrame.halfHeight, eased));
            movingCamera = progress < 1f;
        }
        EnsureTarget();
        portrait.enabled = target != null;
        nextFrame = now + 1f / 30f;
    }

    void EnsureTarget()
    {
        Canvas canvas = image.canvas;
        if (!canvas) return;
        Camera canvasCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        image.rectTransform.GetWorldCorners(corners);
        Vector2 bottom = RectTransformUtility.WorldToScreenPoint(canvasCamera, corners[0]);
        Vector2 top = RectTransformUtility.WorldToScreenPoint(canvasCamera, corners[1]);
        Vector2 right = RectTransformUtility.WorldToScreenPoint(canvasCamera, corners[2]);
        float width = Vector2.Distance(top, right);
        float height = Vector2.Distance(bottom, top);
        if (width < 1f || height < 1f) return;
        // Supersample the actual UI pixels, including CanvasScaler and the Game view.
        // Bound GPU memory at high desktop resolutions and avoid resizing for single pixels.
        int h = Mathf.Clamp(Mathf.CeilToInt(height * 2f / 32f) * 32, 128, 1536);
        int w = Mathf.Clamp(Mathf.RoundToInt(h * width / height / 8f) * 8, 8, 1536);
        if (target && target.width == w && target.height == h) return;
        ReleaseTarget();
        var descriptor = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) {
            sRGB = QualitySettings.activeColorSpace == ColorSpace.Linear,
            msaaSamples = 2
        };
        descriptor.msaaSamples = SystemInfo.GetRenderTextureSupportedMSAASampleCount(descriptor);
        target = new RenderTexture(descriptor) { name = "Co-op wardrobe", filterMode = FilterMode.Bilinear };
        portrait.targetTexture = target;
        image.texture = target;
    }

    public void OnBeginDrag(PointerEventData e) => dragging = e.button == PointerEventData.InputButton.Left;
    public void OnEndDrag(PointerEventData e) => dragging = false;
    public void OnDrag(PointerEventData e)
    {
        if (!orbit || e.button != PointerEventData.InputButton.Left) return;
        var canvas = image.canvas;
        yaw = Mathf.Repeat(yaw + e.delta.x * .65f / Mathf.Max(.1f, canvas ? canvas.scaleFactor : 1f), 360f);
        orbit.localRotation = Quaternion.AngleAxis(yaw, Vector3.up);
        Refresh();
    }

    void ReleaseTarget()
    {
        if (!target) return;
        if (portrait) portrait.targetTexture = null;
        if (image) image.texture = null;
        Destroy(target);
        target = null;
    }

    void OnDisable()
    {
        dragging = false;
        if (stage) stage.SetActive(false);
        ReleaseTarget();
    }
    void OnEnable() { if (stage) { stage.SetActive(true); Refresh(); } }
    void OnDestroy()
    {
        if (stage) Destroy(stage);
        if (studioFloor) Destroy(studioFloor);
        if (previewMaterial) Destroy(previewMaterial);
        ReleaseTarget();
    }
}
