using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

public sealed class CoopActorPassThroughTests
{
    static readonly Vector3 Origin = new Vector3(174f, 0f, 156f);
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    GameObject group;
    bool previouslyInShop;

    [SetUp]
    public void SetUp()
    {
        previouslyInShop = CoopSession.InShop;
        typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, true);
        group = new GameObject("Co-op crossing fixture");
        group.transform.position = Origin;
        Box("Floor_Var01", new Vector3(0, -.15f, 0), new Vector3(13, .3f, 9));
        Box("Cube fixture wall", new Vector3(4f, 1.5f, 0), new Vector3(.4f, 3f, 8f));
    }

    [TearDown]
    public void TearDown()
    {
        if (group) Object.DestroyImmediate(group);
        typeof(CoopSession).GetProperty(nameof(CoopSession.InShop)).SetValue(null, previouslyInShop);
    }

    GameObject Node(string name, Vector3 position)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(group.transform, false);
        obj.transform.localPosition = position;
        return obj;
    }

    BoxCollider Box(string name, Vector3 center, Vector3 size)
    {
        var box = Node(name, center).AddComponent<BoxCollider>();
        box.size = size;
        return box;
    }

    FirstPersonController Player(string name, Vector3 feet)
    {
        var obj = Node(name, feet);
        obj.SetActive(false);
        var capsule = obj.AddComponent<CharacterController>();
        capsule.height = 1.8f;
        capsule.radius = .32f;
        capsule.center = Vector3.up * .9f;
        capsule.skinWidth = .02f;
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.transform.SetParent(obj.transform, false);
        var movement = obj.AddComponent<FirstPersonController>();
        typeof(FirstPersonController).GetField("cameraTransform", Private).SetValue(movement, camera.transform);
        obj.SetActive(true);
        movement.enabled = false; // Move the real capsule deterministically without reading desktop input.
        return movement;
    }

    static void RestoreAt(FirstPersonController player, Vector3 position)
    {
        player.RestoreSaveState(new PlayerSaveRecord { px = position.x, py = position.y, pz = position.z });
    }

    [Test]
    public void TwoPlayerCapsulesCrossInBothDirectionsAfterRestoreAndStillHitTheWallAndFloor()
    {
        var first = Player("First player", Vector3.left * 1.5f);
        var second = Player("Second player", Vector3.right * 1.5f);
        var a = first.GetComponent<CharacterController>();
        var b = second.GetComponent<CharacterController>();
        foreach (float direction in new[] { 1f, -1f })
        {
            RestoreAt(first, Origin + new Vector3(-1.5f * direction, .03f, 0));
            RestoreAt(second, Origin + new Vector3(1.5f * direction, .03f, 0));
            Physics.SyncTransforms();
            float closest = float.PositiveInfinity;
            for (int i = 0; i < 60; i++)
            {
                a.Move(new Vector3(.05f * direction, -.012f, 0));
                b.Move(new Vector3(-.05f * direction, -.012f, 0));
                closest = Mathf.Min(closest, Mathf.Abs(a.transform.position.x - b.transform.position.x));
            }
            Assert.That(closest, Is.LessThan(.09f), "The capsules must occupy the same horizontal position during the crossing");
            Assert.That((a.transform.position.x - Origin.x) * direction, Is.GreaterThan(1.38f));
            Assert.That((b.transform.position.x - Origin.x) * direction, Is.LessThan(-1.38f));
            Assert.That(a.isGrounded && b.isGrounded, Is.True);
            Assert.That(Mathf.Abs(a.transform.position.y), Is.LessThan(.06f));
        }
        CollisionFlags contact = CollisionFlags.None;
        for (int i = 0; i < 140; i++) contact |= a.Move(new Vector3(.055f, -.012f, 0));
        Assert.That((contact & CollisionFlags.Sides) != 0 && a.isGrounded, Is.True);
        Assert.That(a.transform.position.x - Origin.x, Is.InRange(3.36f, 3.60f));
    }

    [Test]
    public void RoomAppearanceAndWardrobeSwapsLeaveThePassageOpenButDoNotMaskARealWall()
    {
        var remote = Node("Cube remote body", Vector3.zero);
        var body = remote.AddComponent<CapsuleCollider>();
        body.height = 1.8f; body.radius = .35f; body.center = Vector3.up * .9f;
        var held = new GameObject("Held item with its own interaction layer");
        held.transform.SetParent(remote.transform, false);
        int cardLayer = LayerMask.NameToLayer(CardLayers.WorldCardLayerName);
        held.layer = cardLayer;
        held.AddComponent<BoxCollider>().isTrigger = true;
        var view = remote.AddComponent<CoopAvatarView>();
        var player = Player("Observer", Vector3.left * 1.25f);
        var capsule = player.GetComponent<CharacterController>();
        var ray = new Ray(Origin + new Vector3(-1.5f, .9f, 0), Vector3.right);
        for (int character = 0; character < CoopAppearance.Characters; character++)
        {
            view.Configure(CoopAppearance.Encode(character, character % CoopAppearance.Outfits));
            Assert.That(view.Model && view.Grip && body.enabled, Is.True);
            Assert.That(held.layer, Is.EqualTo(cardLayer), "Changing clothes must not reassign held items to the actor layer");
            RestoreAt(player, Origin + new Vector3(-1.25f, .03f, 0));
            Physics.SyncTransforms();
            Assert.That(InteractionOcclusion.IsOccluded(ray, 3f, 6f), Is.False);
            Assert.That(InteractionOcclusion.IsOccluded(ray, 5.8f, 6f), Is.True);
            for (int i = 0; i < 50; i++) capsule.Move(new Vector3(.05f, -.012f, 0));
            Assert.That(player.transform.position.x - Origin.x, Is.GreaterThan(1.15f));
        }
    }

#if UNITY_EDITOR || TCG_COOP_SIMULATION
    [UnityTest]
    public IEnumerator ShopDogAndBotWalkDirectlyThroughEachOtherAndThePlayerOnTheBakedShopFloor()
    {
        var ready = typeof(CardInstancedRenderManager).GetProperty(nameof(CardInstancedRenderManager.IsGameplayReady));
        bool wasReady = CardInstancedRenderManager.IsGameplayReady, wasVisible = GameSettings.Current.showDog;
        const string dogPreference = "tcg.settings.showDog";
        int? savedPref = PlayerPrefs.HasKey(dogPreference) ? PlayerPrefs.GetInt(dogPreference) : (int?)null;
        float oldDelta = Time.captureDeltaTime;
        var clips = new AnimationClip[2];
        try
        {
            Time.captureDeltaTime = 1f / 30f;
            ready.SetValue(null, true);
            GameSettings.SetDogVisible(true);
            var template = Node("Test dog visual", Vector3.back * 50f);
            var legacy = template.AddComponent<Animation>();
            legacy.playAutomatically = false;
            for (int i = 0; i < clips.Length; i++)
            {
                clips[i] = new AnimationClip { legacy = true, name = i == 0 ? "Idle1" : "Walk" };
                clips[i].SetCurve("", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0, 0, 1, 0));
            }
            // Exercise an imported visual containing both a solid collider and a trigger.
            var dogBody = template.AddComponent<BoxCollider>();
            dogBody.center = Vector3.up * .4f;
            dogBody.size = new Vector3(.8f, .8f, .8f);
            var trigger = new GameObject("Interaction trigger");
            trigger.transform.SetParent(template.transform, false);
            trigger.AddComponent<SphereCollider>().isTrigger = true;

            var owner = Player("Stationary player", Vector3.up * .03f);
            var areaObj = Node("Shop dog navigation", Vector3.zero);
            areaObj.SetActive(false);
            var area = areaObj.AddComponent<ShopDogArea>();
            void Set(string name, object value) => typeof(ShopDogArea).GetField(name, Private).SetValue(area, value);
            Set("dogPrefab", template);
            Set("animations", clips);
            Set("modelScale", 1f);
            Set("navigationBounds", new Bounds(Origin + Vector3.up, new Vector3(13f, 5f, 9f)));
            Set("spawnPoint", Origin + Vector3.left * 2f + Vector3.up * .06f);
            Set("roamingPoints", new[] { Origin + new Vector3(-2f, .06f, 0), Origin + new Vector3(2f, .06f, 0) });
            Set("upstairsHeight", .06f); // Both endpoints in this flat fixture use the same storey.
            Physics.SyncTransforms();
            areaObj.SetActive(true);
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!area.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(area.IsReady, Is.True, "The shop dog must initialize its real navigation surface");
            var dog = area.GetComponentInChildren<ShopDogController>();
            Assert.That(dog && dog.GetComponent<ShopDogGroundAlignment>(), Is.True);
            dog.enabled = false; // Drive the production agent through a specific head-on route.
            var dogAgent = dog.GetComponent<NavMeshAgent>();
            var interactable = dog.GetComponentsInChildren<Collider>().Single(c => c.isTrigger);
            Assert.That(interactable.enabled && interactable.gameObject.layer == trigger.layer, Is.True);
            var bots = Node("Local multiplayer bot manager", Vector3.zero).AddComponent<CoopBotShop>();
            bots.enabled = false;
            typeof(CoopBotShop).GetField("area", Private).SetValue(bots, area);
            typeof(CoopBotShop).GetMethod("StartRoom", Private).Invoke(bots, new object[] { owner });
            var walkers = bots.GetComponentsInChildren<NavMeshAgent>();
            Assert.That(walkers.Length, Is.EqualTo(3));
            foreach (var bot in walkers)
            {
                Assert.That(bot.isOnNavMesh && bot.GetComponent<CoopAvatarView>().Model, Is.True);
                Assert.That(bot.obstacleAvoidanceType, Is.EqualTo(ObstacleAvoidanceType.NoObstacleAvoidance));
            }
            Assert.That(dogAgent.obstacleAvoidanceType, Is.EqualTo(ObstacleAvoidanceType.NoObstacleAvoidance));
            var teammate = walkers[0];
            foreach (var walker in new[] { dogAgent, teammate })
            {
                walker.speed = 3f;
                walker.acceleration = 40f;
                walker.autoBraking = false;
                walker.stoppingDistance = .05f;
            }
            Vector3 playerBefore = owner.transform.position;
            foreach (float direction in new[] { 1f, -1f })
            {
                Assert.That(area.TryApproach(Origin - Vector3.right * (2f * direction), .8f, out Vector3 start), Is.True);
                Assert.That(area.TryApproach(Origin + Vector3.right * (2f * direction), .8f, out Vector3 end), Is.True);
                Assert.That(dogAgent.Warp(start), Is.True, $"Dog must bind to the sampled floor at {start:F3}");
                Assert.That(teammate.Warp(end), Is.True, $"Bot must bind to the sampled floor at {end:F3}");
                dogAgent.isStopped = teammate.isStopped = false;
                Assert.That(dogAgent.SetDestination(end) && teammate.SetDestination(start), Is.True);
                float closest = float.PositiveInfinity, deviation = 0f;
                for (int frame = 0; frame < 120; frame++)
                {
                    yield return null;
                    Vector3 dogAt = dogAgent.transform.position, peerAt = teammate.transform.position;
                    closest = Mathf.Min(closest, Vector2.Distance(new Vector2(dogAt.x, dogAt.z), new Vector2(peerAt.x, peerAt.z)));
                    deviation = Mathf.Max(deviation, Mathf.Abs(dogAt.z - Origin.z), Mathf.Abs(peerAt.z - Origin.z));
                    if ((dogAt.x - Origin.x) * direction > 1.75f && (peerAt.x - Origin.x) * direction < -1.75f) break;
                }
                Assert.That((dog.transform.position.x - Origin.x) * direction, Is.GreaterThan(1.7f));
                Assert.That((teammate.transform.position.x - Origin.x) * direction, Is.LessThan(-1.7f));
                Assert.That(closest, Is.LessThan(.22f), "The agents must overlap instead of waiting for one another");
                Assert.That(deviation, Is.LessThan(.16f), "A head-on encounter must not cause a sideways detour");
                Assert.That(Vector3.Distance(owner.transform.position, playerBefore), Is.LessThan(.01f));
            }
            var filter = new NavMeshQueryFilter { agentTypeID = ShopDogArea.AgentTypeId, areaMask = 1 };
            Assert.That(area.TryApproach(Origin, .8f, out Vector3 middle), Is.True);
            Assert.That(NavMesh.Raycast(middle, middle + Vector3.right * 5.5f, out var boundary, filter), Is.True);
            Assert.That(boundary.position.x - Origin.x, Is.InRange(2.5f, 3.85f), "The baked wall remains impassable");
            GameSettings.SetDogVisible(false);
            Assert.That(dog.gameObject.activeInHierarchy && dogAgent.isOnNavMesh, Is.True);
            foreach (var renderer in dog.GetComponentsInChildren<Renderer>(true)) Assert.That(renderer.forceRenderingOff, Is.True);
            GameSettings.SetDogVisible(true);
            foreach (var renderer in dog.GetComponentsInChildren<Renderer>(true)) Assert.That(renderer.forceRenderingOff, Is.False);
            Assert.That(dog.gameObject.activeInHierarchy && dogAgent.isOnNavMesh, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(group);
            foreach (AnimationClip clip in clips) if (clip) Object.DestroyImmediate(clip);
            GameSettings.SetDogVisible(wasVisible);
            if (savedPref.HasValue) PlayerPrefs.SetInt(dogPreference, savedPref.Value);
            else PlayerPrefs.DeleteKey(dogPreference);
            PlayerPrefs.Save();
            Time.captureDeltaTime = oldDelta;
            ready.SetValue(null, wasReady);
        }
    }
#endif
}
