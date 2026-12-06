using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class CoopAvatarTests
{
    [UnityTest]
    public IEnumerator PlayerNameFollowsHeadAndStaysReadableBeyondEighteenMetres()
    {
        var existingCameras = GameObject.FindGameObjectsWithTag("MainCamera");
        var group = new GameObject("Nameplate camera fixture");
        var target = new RenderTexture(800, 450, 24);
        Texture2D sample = null;
        Material wallMaterial = null;
        try
        {
            foreach (var previous in existingCameras) previous.tag = "Untagged";
            group.transform.position = new Vector3(180, 12, 180);
            var actor = new GameObject("Remote teammate");
            actor.transform.SetParent(group.transform, false);
            var view = actor.AddComponent<CoopAvatarView>();
            view.Configure(0);
            view.SetPlayerName("Hana", Color.white, 11);
            var tag = actor.GetComponentInChildren<TMPro.TextMeshPro>();
            var head = view.Model.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
            var cameraObject = new GameObject("Local camera");
            cameraObject.transform.SetParent(group.transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.targetTexture = target;
            camera.cullingMask = 0;
            camera.farClipPlane = 80f;
            camera.fieldOfView = 60f;
            float GlyphHeight()
            {
                tag.ForceMeshUpdate();
                var h = tag.textInfo.characterInfo[0];
                return camera.WorldToScreenPoint(tag.transform.TransformPoint(h.topLeft)).y -
                    camera.WorldToScreenPoint(tag.transform.TransformPoint(h.bottomLeft)).y;
            }
            camera.transform.position = head.position + Vector3.up * .29f - Vector3.forward * 1f;
            yield return null;
            yield return null;
            Assert.That(tag.enabled && !tag.isOverlay, Is.True);
            Assert.That(tag.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(GlyphHeight(), Is.GreaterThan(14f));

            foreach (float fov in new[] { 60f, 95f })
            {
                camera.fieldOfView = fov;
                camera.transform.position = head.position + Vector3.up * .29f - Vector3.forward * 32f;
                yield return null;
                yield return null;
                Assert.That(tag.enabled, Is.True);
                Assert.That(GlyphHeight(), Is.GreaterThanOrEqualTo(13.5f * .7f));
                Assert.That(tag.transform.position.x, Is.EqualTo(head.position.x).Within(.025f));
                Assert.That(tag.transform.position.z, Is.EqualTo(head.position.z).Within(.025f));
                Assert.That(tag.transform.position.y, Is.GreaterThan(head.position.y + .28f));
                Assert.That(Quaternion.Angle(tag.transform.rotation, camera.transform.rotation), Is.LessThan(.1f));
            }
            var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target };
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(camera, request))
            {
                const int fixtureLayer = 30;
                camera.cullingMask = 1 << fixtureLayer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.allowHDR = false;
                tag.gameObject.layer = fixtureLayer;
                sample = new Texture2D(32, 32, TextureFormat.RGB24, false);
                byte BrightestPixel()
                {
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                    var h = tag.textInfo.characterInfo[0];
                    var pixel = camera.WorldToScreenPoint(tag.transform.TransformPoint((h.topLeft + h.bottomRight) * .5f));
                    var previous = RenderTexture.active;
                    try
                    {
                        RenderTexture.active = target;
                        sample.ReadPixels(new Rect(Mathf.RoundToInt(pixel.x) - 16, Mathf.RoundToInt(pixel.y) - 16, 32, 32), 0, 0);
                        return sample.GetPixels32().Max(c => c.r);
                    }
                    finally { RenderTexture.active = previous; }
                }
                Assert.That(BrightestPixel(), Is.GreaterThan(100), "Distant name must draw visible glyphs");
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.SetParent(group.transform, false);
                wall.layer = fixtureLayer;
                wall.transform.position = Vector3.Lerp(camera.transform.position, tag.transform.position, .5f);
                wall.transform.localScale = new Vector3(12f, 12f, 1f);
                wallMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                wallMaterial.SetColor("_BaseColor", Color.black);
                wall.GetComponent<Renderer>().sharedMaterial = wallMaterial;
                Assert.That(BrightestPixel(), Is.LessThan(60), "An opaque wall must cover the distant name");
            }
            camera.transform.Rotate(0f, 180f, 0f);
            yield return null;
            yield return null;
            Assert.That(tag.enabled, Is.False, "A teammate behind the camera must not have a visible label");
        }
        finally
        {
            Object.DestroyImmediate(group);
            target.Release();
            Object.DestroyImmediate(target);
            if (sample) Object.DestroyImmediate(sample);
            if (wallMaterial) Object.DestroyImmediate(wallMaterial);
            foreach (var previous in existingCameras) if (previous) previous.tag = "MainCamera";
        }
    }

    [UnityTest]
    public IEnumerator OverlappingPlayerNamesUseStableRoomIdsAndReturnToTheirHeads()
    {
        var existingCameras = GameObject.FindGameObjectsWithTag("MainCamera");
        var group = new GameObject("Overlapping nameplates");
        var target = new RenderTexture(800, 450, 24);
        try
        {
            foreach (var previous in existingCameras) previous.tag = "Untagged";
            group.transform.position = new Vector3(200f, 0f, 200f);
            var cameraObject = new GameObject("Local camera");
            cameraObject.transform.SetParent(group.transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.targetTexture = target;
            camera.cullingMask = 0;
            camera.transform.localPosition = new Vector3(0f, 2f, -31f);
            var views = new CoopAvatarView[3];
            var labels = new TMPro.TextMeshPro[3];
            for (int i = views.Length - 1; i >= 0; i--)
            {
                var actor = new GameObject("Bot " + (i + 1));
                actor.transform.SetParent(group.transform, false);
                views[i] = actor.AddComponent<CoopAvatarView>();
                views[i].SetPlayerName(actor.name, Color.white, (ulong)(10 + i));
                labels[i] = actor.GetComponentInChildren<TMPro.TextMeshPro>();
            }
            Vector2 GlyphRange(int i)
            {
                var label = labels[i];
                var bounds = label.mesh.bounds;
                return new Vector2(camera.WorldToScreenPoint(label.transform.TransformPoint(bounds.min)).y,
                    camera.WorldToScreenPoint(label.transform.TransformPoint(bounds.max)).y);
            }
            yield return null;
            yield return null;
            Assert.That(GlyphRange(1).x, Is.GreaterThan(GlyphRange(0).y + 1f));
            Assert.That(GlyphRange(2).x, Is.GreaterThan(GlyphRange(1).y + 1f));

            // Re-register the player with the lowest id after the others.
            views[0].gameObject.SetActive(false);
            views[0].gameObject.SetActive(true);
            yield return null;
            yield return null;
            Assert.That(GlyphRange(1).x, Is.GreaterThan(GlyphRange(0).y + 1f));
            Assert.That(GlyphRange(2).x, Is.GreaterThan(GlyphRange(1).y + 1f));
            views[1].transform.localPosition = Vector3.right * 12f;
            yield return new WaitForSecondsRealtime(.75f);
            Assert.That(labels[1].transform.position.y, Is.EqualTo(labels[0].transform.position.y).Within(.015f));
            Assert.That(GlyphRange(2).x - GlyphRange(0).y, Is.InRange(1f, 6f));
        }
        finally
        {
            Object.DestroyImmediate(group);
            target.Release();
            Object.DestroyImmediate(target);
            foreach (var previous in existingCameras) if (previous) previous.tag = "MainCamera";
        }
    }

    [UnityTest]
    public IEnumerator FeetReleaseForStandingAndMovingJumpsAndReplantAfterLanding()
    {
        var group = new GameObject("Jump presentation fixture");
        float originalDelta = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30f;
            group.SetActive(false);
            group.transform.position = new Vector3(250f, 20f, 250f);
            group.AddComponent<ShopDogArea>().enabled = false;
            var floor = new GameObject("Floor_Var01");
            floor.transform.SetParent(group.transform, false);
            var surface = floor.AddComponent<BoxCollider>();
            surface.center = Vector3.down * .1f;
            surface.size = new Vector3(8f, .2f, 12f);
            group.SetActive(true);
            Physics.SyncTransforms();

            var rigs = new Animator[2];
            var actors = new Transform[2];
            for (int i = 0; i < rigs.Length; i++)
            {
                actors[i] = new GameObject("Simulated peer").transform;
                actors[i].SetParent(group.transform, false);
                actors[i].localPosition = Vector3.right * i;
                var view = actors[i].gameObject.AddComponent<CoopAvatarView>();
                view.Configure(CoopAppearance.Encode(i, 0));
                rigs[i] = view.Model.GetComponent<Animator>();
            }
            yield return null;
            yield return null;
            float forward = 0f;
            foreach (float height in new[] { .18f, .36f, .58f, .85f, 1.1f, .85f, .58f, .35f, .18f, 0f })
            {
                forward += .13f;
                for (int i = 0; i < actors.Length; i++)
                    actors[i].localPosition = new Vector3(i, height, i * forward);
                yield return null;
                yield return null;
                foreach (var rig in rigs)
                {
                    Assert.That(rig.GetComponent<CoopFootPlacement>().FeetReleased, Is.EqualTo(height > 0f));
                    var ankle = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                    Assert.That(ankle.position.y - rig.transform.position.y, Is.GreaterThan(-.04f),
                        "A jumping peer's ankle must travel with the body");
                }
            }
            yield return new WaitForSeconds(.35f);
            foreach (var rig in rigs)
            {
                float sole = rig.GetBoneTransform(HumanBodyBones.LeftFoot).position.y - rig.leftFeetBottomHeight;
                Assert.That(sole, Is.EqualTo(group.transform.position.y).Within(.04f));
            }

            // Move up a 20 cm tread in one network interpolation step. The
            // forward probe sees the next physical support during the approach.
            var tread = new GameObject("Ladder");
            tread.transform.SetParent(group.transform, false);
            tread.transform.localPosition = new Vector3(0f, .1f, .7f);
            tread.AddComponent<BoxCollider>().size = new Vector3(1f, .2f, 1f);
            Physics.SyncTransforms();
            actors[0].localPosition = new Vector3(0f, .16f, .12f);
            yield return null;
            yield return null;
            Assert.That(rigs[0].GetComponent<CoopFootPlacement>().FeetReleased, Is.False);
            actors[0].localPosition = new Vector3(0f, .2f, .32f);
            yield return null;
            yield return null;
            Assert.That(rigs[0].GetComponent<CoopFootPlacement>().FeetReleased, Is.False);
        }
        finally
        {
            Time.captureDeltaTime = originalDelta;
            Object.DestroyImmediate(group);
        }
    }

    [UnityTest]
    public IEnumerator AscendingHumanoidsTransferWeightBetweenPhysicalTreadsWithoutPopping()
        => WalkStaircase(false);

    [UnityTest]
    public IEnumerator DescendingHumanoidsTransferWeightBetweenPhysicalTreadsWithoutPopping()
        => WalkStaircase(true);

    static IEnumerator WalkStaircase(bool descending)
    {
        const float run = .22f, rise = .245f;
        const int treads = 11;
        var group = new GameObject("Humanoid stair gait fixture");
        float originalDelta = Time.captureDeltaTime;
        var baked = new Mesh();
        var vertices = new List<Vector3>();
        try
        {
            Time.captureDeltaTime = 1f / 30f;
            group.SetActive(false);
            group.transform.position = new Vector3(260f, 20f, 260f);
            group.AddComponent<ShopDogArea>().enabled = false;
            void Surface(string name, Vector3 center, Vector3 size)
            {
                var level = new GameObject(name);
                level.transform.SetParent(group.transform, false);
                level.transform.localPosition = center;
                level.AddComponent<BoxCollider>().size = size;
            }
            Surface("Floor_Var01", Vector3.down * .05f, new Vector3(4f, .1f, 8f));
            for (int i = 0; i < treads; i++)
                Surface("Ladder", new Vector3(0f, (i + 1) * rise - .025f, (i + .5f) * run), new Vector3(2f, .05f, run));
            Surface("Ladder", new Vector3(0f, treads * rise - .05f, treads * run + 1f), new Vector3(2f, .1f, 2f));
            group.SetActive(true);
            Physics.SyncTransforms();

            var walkers = descending ? new[] { (0, .60f), (2, .82f), (0, 3.15f), (2, 3.15f) } : new[] { (0, .60f), (2, .82f) };
            foreach (var (appearance, pace) in walkers)
            {
                Time.captureDeltaTime = pace > 1f ? 1f / 60f : 1f / 30f;
                var actor = new GameObject("Simulated shop peer");
                actor.transform.SetParent(group.transform, false);
                float start = descending ? treads * run + .6f : -.6f;
                int direction = descending ? -1 : 1;
                actor.transform.localPosition = new Vector3(0f, descending ? treads * rise : 0f, start);
                actor.transform.forward = Vector3.forward * direction;
                var view = actor.AddComponent<CoopAvatarView>();
                view.Configure(CoopAppearance.Encode(appearance, 0));
                var rig = view.Model.GetComponent<Animator>();
                var ankles = new[] { rig.GetBoneTransform(HumanBodyBones.LeftFoot), rig.GetBoneTransform(HumanBodyBones.RightFoot) };
                var shoe = view.Model.GetComponentsInChildren<SkinnedMeshRenderer>().First(r =>
                    r.enabled && r.name.StartsWith("shoe", System.StringComparison.OrdinalIgnoreCase));
                yield return null;

                int sampled = 0, supported = 0, lastSupport = -1, transfers = 0;
                float lastSupportHeight = 0f, largestStep = 0f;
                var previous = new[] { ankles[0].position, ankles[1].position };
                var gap = new float[2];
                var supportHeight = new float[2];
                for (float walked = 0f; walked <= run * 9 + .6f; walked += pace * Time.captureDeltaTime)
                {
                    float z = start + direction * walked;
                    float y = Mathf.Clamp((z + run * .5f) * rise / run, 0f, treads * rise);
                    actor.transform.localPosition = new Vector3(0f, y, z);
                    yield return null;
                    if (z >= run * 1.5f && z <= run * 9.5f)
                    {
                        sampled++;
                        shoe.BakeMesh(baked, false);
                        baked.GetVertices(vertices);
                        gap[0] = gap[1] = float.PositiveInfinity;
                        int stride = Mathf.Max(1, vertices.Count / 500);
                        for (int i = 0; i < vertices.Count; i += stride)
                        {
                            Vector3 p = shoe.transform.position + shoe.transform.rotation * vertices[i];
                            int side = (p - ankles[0].position).sqrMagnitude <= (p - ankles[1].position).sqrMagnitude ? 0 : 1;
                            int tread = Mathf.Clamp(Mathf.FloorToInt((p.z - group.transform.position.z) / run) + 1, 0, treads);
                            float floor = group.transform.position.y + tread * rise;
                            if (p.y - floor >= gap[side]) continue;
                            gap[side] = p.y - floor;
                            supportHeight[side] = floor;
                        }
                        int bearing = -1;
                        for (int side = 0; side < 2; side++)
                        {
                            Vector3 movement = ankles[side].position - previous[side];
                            largestStep = Mathf.Max(largestStep, direction * movement.y);
                            // A swinging sneaker can cross the edge. A weight-bearing shoe
                            // is both near the tread and almost stationary horizontally.
                            if (Mathf.Abs(gap[side]) <= .09f && Vector3.ProjectOnPlane(movement, Vector3.up).magnitude < .017f
                                && (bearing < 0 || lastSupport == side))
                                bearing = side;
                        }
                        if (bearing >= 0)
                        {
                            supported++;
                            if (lastSupport >= 0 && lastSupport != bearing &&
                                direction * (supportHeight[bearing] - lastSupportHeight) > rise * .55f) transfers++;
                            lastSupport = bearing;
                            lastSupportHeight = supportHeight[bearing];
                        }
                    }
                    previous[0] = ankles[0].position;
                    previous[1] = ankles[1].position;
                }
                Assert.That(supported, Is.GreaterThan(sampled * .77f), $"A shoe should carry the character on the stairs ({supported}/{sampled})");
                Assert.That(transfers, Is.GreaterThanOrEqualTo(3), "Successive supports should transfer between legs");
                Assert.That(largestStep, Is.LessThan(rise * .66f), "An ankle should not cross a whole riser in one frame");
                Object.DestroyImmediate(actor);
            }
        }
        finally
        {
            Time.captureDeltaTime = originalDelta;
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(group);
        }
    }

    [Test]
    public void RemoteMovementIgnoresLatePacketsAndStopsAtTheLastConfirmedPose()
    {
        var actor = new GameObject("Remote pose receiver");
        try
        {
            var motion = new CoopRemoteMotion();
            var packets = new List<(float due, uint sequence, float z)>();
            int dropped = 0, stale = 0;
            float longestPause = 0f, pause = 0f, maxAdvance = 0f;
            // Cross sequence wrap while walking. Delay, reorder, duplicate and lose packets.
            uint first = uint.MaxValue - 9;
            motion.Receive(actor.transform, Vector3.zero, 350f, 0f, first);
            for (int frame = 1; frame <= 300; frame++)
            {
                float now = frame / 60f;
                if (frame % 6 == 0 && frame <= 216)
                {
                    int index = frame / 6;
                    uint sequence = unchecked(first + (uint)index);
                    float z = Mathf.Min(now, 3f) * 3.15f;
                    if (index % 9 == 0) dropped++;
                    else
                    {
                        float delay = index % 13 == 4 ? .235f : index % 3 == 0 ? .13f : .075f;
                        packets.Add((now + delay, sequence, z));
                        if (index % 7 == 0) packets.Add((now + delay + .02f, sequence, z));
                    }
                }
                for (int i = 0; i < packets.Count;)
                {
                    var p = packets[i];
                    if (p.due > now) { i++; continue; }
                    if (!motion.Accepts(p.sequence)) stale++;
                    motion.Receive(actor.transform, Vector3.forward * p.z, 10f, now, p.sequence);
                    packets.RemoveAt(i);
                }
                float before = actor.transform.position.z;
                motion.Render(actor.transform, now);
                float advance = actor.transform.position.z - before;
                Assert.That(advance, Is.GreaterThanOrEqualTo(-.001f));
                if (now > .6f && now < 3f)
                {
                    maxAdvance = Mathf.Max(maxAdvance, advance);
                    pause = advance < .001f ? pause + 1f / 60f : 0f;
                    longestPause = Mathf.Max(pause, longestPause);
                }
            }
            Assert.That(dropped, Is.Positive);
            Assert.That(stale, Is.Positive);
            Assert.That(longestPause, Is.LessThan(.13f));
            Assert.That(maxAdvance, Is.LessThan(3.15f * 2f / 60f));
            Assert.That(actor.transform.position.z, Is.EqualTo(9.45f).Within(.001f));
            Assert.That(Mathf.DeltaAngle(actor.transform.eulerAngles.y, 10f), Is.EqualTo(0f).Within(.01f));
            motion.Receive(actor.transform, Vector3.left * 12f, 135f, 5.2f, unchecked(first + 40));
            motion.Render(actor.transform, 5.2f);
            Assert.That(actor.transform.position, Is.EqualTo(Vector3.left * 12f));
        }
        finally { Object.DestroyImmediate(actor); }
    }

    [UnityTest]
    public IEnumerator CharactersWalkForwardAndBackwardsAtTravelSpeed()
    {
        var group = new GameObject("Walking characters");
        var rigs = new List<Animator>();
        try
        {
            for (int i = 0; i < CoopAppearance.Characters; i++)
            {
                var actor = new GameObject("Player");
                actor.transform.SetParent(group.transform, false);
                var view = actor.AddComponent<CoopAvatarView>();
                view.Configure(CoopAppearance.Encode(i, 0));
                var rig = view.Model.GetComponent<Animator>();
                Assert.That(rig.GetComponent<CoopFootPlacement>(), Is.Not.Null);
                rigs.Add(rig);
            }
            var preview = new GameObject("Wardrobe preview");
            preview.transform.SetParent(group.transform, false);
            var wardrobe = preview.AddComponent<CoopAvatarView>();
            wardrobe.Configure(0, groundFeet: false);
            Assert.That(wardrobe.Model.GetComponent<CoopFootPlacement>(), Is.Null);
            Assert.That(wardrobe.Model.transform.localScale, Is.EqualTo(Vector3.one * 1.2f));

            foreach (int direction in new[] { 1, -1 })
            {
                float until = Time.time + .7f;
                while (Time.time < until)
                {
                    group.transform.position += Vector3.forward * (direction * 1.55f * Time.deltaTime);
                    yield return null;
                }
                foreach (var rig in rigs)
                {
                    Assert.That(rig.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Walk"), Is.True);
                    Assert.That(direction * rig.GetFloat("Cadence"), Is.InRange(.7f, 1.1f));
                    Assert.That(rig.GetCurrentAnimatorStateInfo(0).speedMultiplier * direction, Is.GreaterThan(0f));
                }
            }
            yield return new WaitForSeconds(.8f);
            foreach (var rig in rigs)
                Assert.That(rig.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), Is.True);
        }
        finally
        {
            Object.DestroyImmediate(group);
        }
    }

    [UnityTest]
    public IEnumerator NormalMovementAndShiftRunningUseDifferentClips()
    {
        var player = new GameObject("Remote player");
        float previousDelta = Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime = 1f / 30f;
            var view = player.AddComponent<CoopAvatarView>();
            view.Configure(0);
            view.WalkingSpeed = 3.15f;
            var rig = view.Model.GetComponent<Animator>();
            Assert.That(view.Model.transform.localScale, Is.EqualTo(Vector3.one * 1.2f));
            foreach (var (enabled, speed, state) in new[] {
                (false, view.WalkingSpeed, "Walk"),
                (false, view.WalkingSpeed * 1.4f, "Walk"),
                (true, view.WalkingSpeed, "Walk"),
                (true, view.WalkingSpeed * 1.4f, "Run"),
                (true, 0f, "Idle") })
            {
                view.RunEnabled = enabled;
                for (int frame = 0; frame < 35; frame++)
                {
                    player.transform.position += Vector3.forward * (speed * Time.deltaTime);
                    yield return null;
                }
                Assert.That(rig.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + state), Is.True);
                if (state == "Run")
                    Assert.That(rig.GetCurrentAnimatorClipInfo(0)[0].clip.name, Is.EqualTo("Jogging"));
            }
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            Assert.That(Vector3.Angle(head.position - hips.position, Vector3.up), Is.LessThan(15f));
        }
        finally
        {
            Time.captureDeltaTime = previousDelta;
            Object.DestroyImmediate(player);
        }
    }

    [TestCase(0)]
    [TestCase(2)]
    public void QuietIdleAndJogStayCenteredOnBothBodyRigs(int appearance)
    {
        var player = new GameObject("Motion sampling fixture");
        try
        {
            var view = player.AddComponent<CoopAvatarView>();
            view.Configure((byte)appearance, groundFeet: false);
            var rig = view.Model.GetComponent<Animator>();
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            float armDrop = rig.GetBoneTransform(HumanBodyBones.RightUpperArm).position.y -
                rig.GetBoneTransform(HumanBodyBones.RightHand).position.y;
            Assert.That(armDrop, Is.GreaterThan(.25f), "A freshly equipped appearance should already have its arms relaxed");
            var hips = rig.GetBoneTransform(HumanBodyBones.Hips);
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            rig.Play("Base Layer.Idle", 0, 0f);
            rig.Update(0f);
            var headBounds = new Bounds(head.position, Vector3.zero);
            var hipBounds = new Bounds(hips.position, Vector3.zero);
            for (int frame = 0; frame < 120; frame++)
            {
                rig.Update(1f / 30f);
                headBounds.Encapsulate(head.position);
                hipBounds.Encapsulate(hips.position);
            }
            Assert.That(headBounds.size.x, Is.LessThan(.06f), "Idle sways sideways");
            Assert.That(hipBounds.size.x, Is.LessThan(.04f), "Idle shifts weight between legs");
            Assert.That(headBounds.size.magnitude, Is.GreaterThan(.001f), "Idle is a frozen pose");

            rig.SetFloat("Moving", 4.41f);
            rig.SetBool("Running", true);
            rig.SetFloat("RunCadence", 1f);
            rig.Play("Base Layer.Run", 0, 0f);
            rig.Update(0f);
            var jogBounds = new Bounds(hips.position, Vector3.zero);
            for (int frame = 0; frame < 90; frame++)
            {
                rig.Update(1f / 30f);
                jogBounds.Encapsulate(hips.position);
            }
            Assert.That(jogBounds.size.z, Is.LessThan(.32f), "The jog must not transport the visual through the room");
            Assert.That(jogBounds.size.y, Is.GreaterThan(.035f), "Jogging motion was not retargeted");
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void FourCharactersShareLocomotionAndEachHasTwoDistinctOutfits()
    {
        var heads = new HashSet<Mesh>();
        RuntimeAnimatorController locomotion = null;
        for (int actor=0; actor<CoopAppearance.Characters; actor++)
        {
            Mesh[] previous = null;
            for (int outfit=0; outfit<CoopAppearance.Outfits; outfit++)
            {
                byte id = CoopAppearance.Encode(actor, outfit);
                var prefab = Resources.Load<GameObject>("Coop/Look" + id);
                Assert.That(prefab, Is.Not.Null, "Appearance " + id);
                var rig = prefab.GetComponent<Animator>();
                Assert.That(rig.isHuman && rig.avatar.isValid);
                if (!locomotion) locomotion = rig.runtimeAnimatorController;
                Assert.That(rig.runtimeAnimatorController, Is.SameAs(locomotion));
                var meshes = prefab.GetComponentsInChildren<SkinnedMeshRenderer>();
                Assert.That(meshes.All(m => m.sharedMesh && m.bones.All(b => b)));
                foreach(var material in meshes.SelectMany(m => m.sharedMaterials))
                    Assert.That(material && material.shader && material.shader.isSupported && material.shader.name != "Hidden/InternalErrorShader", material ? material.name : "Missing material");
                var head = meshes.First(m => m.name.ToLowerInvariant().Contains("_head.")).sharedMesh;
                if(outfit == 0) Assert.That(heads.Add(head), Is.True);
                var selected = meshes.Select(m => m.sharedMesh).ToArray();
                if(previous != null) Assert.That(selected.Except(previous).Any(), Is.True);
                previous = selected;
            }
        }
        Assert.That(locomotion.animationClips.Where(c => c.humanMotion && c.isLooping).Select(c => c.name),
            Is.EquivalentTo(new[] { "Breathing Idle", "Walking", "Jogging" }));
    }

    [UnityTest]
    public IEnumerator CardFanIsPinchedBetweenTheThumbAndIndexForEveryCharacter()
    {
        var actor = new GameObject("Observed card carrier");
        var view = actor.AddComponent<CoopAvatarView>();
        var anchor = CoopHeldAnchor.Create("Observed card");
        try
        {
            for (int character = 0; character < CoopAppearance.Characters; character++)
            {
                view.Configure(CoopAppearance.SavedAppearance(character));
                var rig = view.Model.GetComponentInChildren<Animator>();
                anchor.Follow(actor.transform);
                foreach (float halfDepth in new[] { .0008f, .004f, .012f, .036f })
                {
                    int count = halfDepth < .002f ? 1 : halfDepth < .01f ? 5 : 15;
                    anchor.SetFanSlot(0, count, halfDepth - .001f, halfDepth);
                    actor.transform.rotation = Quaternion.Euler(0, character * 49 + count, 0);
                    yield return null;
                    yield return null;
                    Vector3 Pad(HumanBodyBones bone)
                    {
                        var distal = rig.GetBoneTransform(bone);
                        return view.Grip.InverseTransformPoint(Vector3.Lerp(distal.position, distal.GetChild(0).position, .72f));
                    }
                    var thumb = Pad(HumanBodyBones.RightThumbDistal);
                    var index = Pad(HumanBodyBones.RightIndexDistal);
                    string pose = $"character {character}, {count} cards; thumb {thumb:F3}, index {index:F3}";
                    Assert.That(index.z - halfDepth, Is.InRange(.001f, .012f), pose);
                    Assert.That(-thumb.z - halfDepth, Is.InRange(.0001f, .014f), pose);
                    Assert.That(Mathf.Abs(thumb.x), Is.LessThan(.045f), pose);
                    Assert.That(Mathf.Abs(index.x), Is.LessThan(.045f), pose);
                    Assert.That(view.Grip.InverseTransformPoint(rig.GetBoneTransform(HumanBodyBones.RightHand).position).y,
                        Is.LessThan(-.025f), "wrist below the cards: " + pose);
                }
            }
        }
        finally { Object.DestroyImmediate(anchor.gameObject); Object.DestroyImmediate(actor); }
    }

    [Test]
    public void WardrobeSwapKeepsTheGripAndRepeatedPosesReuseTheModel()
    {
        var body = new GameObject("Remote avatar");
        var view = body.AddComponent<CoopAvatarView>();
        var anchor = CoopHeldAnchor.Create("Held item");
        try
        {
            view.Configure(0);
            view.SetPlayerName("Ada <Co-op>\nTR", Color.green, 11);
            var tag = body.GetComponentInChildren<TMPro.TextMeshPro>();
            Assert.That(tag.text, Is.EqualTo("Ada <Co-op> TR"));
            Assert.That(tag.richText, Is.False);
            var grip = view.Grip;
            var model = view.Model;
            Assert.That(model && grip);
            anchor.Follow(body.transform);
            anchor.Follow(body.transform);
            Assert.That(view.ItemsHeld, Is.EqualTo(1));
            view.Configure(0);
            Assert.That(view.Model, Is.SameAs(model));
            view.Configure(7);
            view.SetPlayerName("Ada", Color.cyan, 11);
            Assert.That(body.GetComponentsInChildren<TMPro.TextMeshPro>(), Has.Length.EqualTo(1));
            Assert.That(tag.text, Is.EqualTo("Ada"));
            Assert.That(tag.transform.position.y, Is.GreaterThan(view.Grip.position.y));
            Assert.That(view.Grip, Is.SameAs(grip));
            Assert.That(view.Model, Is.Not.SameAs(model));
            anchor.Follow(null);
            Assert.That(anchor.gameObject.activeSelf, Is.False);
            Assert.That(view.ItemsHeld, Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(anchor.gameObject);
            Object.DestroyImmediate(body);
        }
    }
}
