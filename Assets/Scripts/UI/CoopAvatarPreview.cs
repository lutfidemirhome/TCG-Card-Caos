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
    RenderTexture target;
    readonly Vector3[] corners = new Vector3[4];
    float nextFrame, yaw;
    bool dragging;
    const int Layer = 31;

    public void Show(byte appearance)
    {
        if (!stage)
        {
            stage = new GameObject("Wardrobe studio");
            stage.transform.position = new Vector3(0, -256, 0);
            image = GetComponent<RawImage>();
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
            cameraObject.transform.localPosition = Vector3.back * 3.5f;
            portrait = cameraObject.AddComponent<Camera>();
            portrait.orthographic = true;
            portrait.orthographicSize = 1.08f;
            portrait.nearClipPlane = .1f;
            portrait.farClipPlane = 6;
            portrait.clearFlags = CameraClearFlags.SolidColor;
            portrait.backgroundColor = new Color(.10f, .15f, .22f);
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
        }
        if (view.Appearance != appearance || !view.Model)
        {
            view.Configure(appearance, groundFeet: false);
            if (!view.Model) return;
            foreach (var part in view.Model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layer;
            var rig = view.Model.GetComponent<Animator>();
            rig.updateMode = AnimatorUpdateMode.UnscaledTime;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // Orbit the centre of the planted feet about world up. The actor itself
            // never rotates or translates in response to the pointer.
            Vector3 feet = (rig.GetBoneTransform(HumanBodyBones.LeftFoot).position
                + rig.GetBoneTransform(HumanBodyBones.RightFoot).position) * .5f;
            Vector3 pivot = stage.transform.InverseTransformPoint(feet);
            orbit.localPosition = new Vector3(pivot.x, 0f, pivot.z);
            portrait.transform.localPosition = new Vector3(0f, .79f * view.Model.transform.localScale.y, -3.5f);
        }
        Refresh();
    }

    void Refresh() { nextFrame = 0; }
    void LateUpdate()
    {
        if (!portrait) return;
        float now = Time.unscaledTime;
        portrait.enabled = dragging || now >= nextFrame;
        if (!portrait.enabled) return;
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
        var descriptor = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { msaaSamples = 2 };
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
        ReleaseTarget();
    }
}
