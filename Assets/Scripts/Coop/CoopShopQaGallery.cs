#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class CoopShopQaPlayer
{
    void CheckGallerySignCables()
    {
        int shortened = 0;
        foreach (var shelf in FindObjectsByType<CardShelf>())
        foreach (var filter in shelf.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.name != CabinetSignCompleteOverlay.SignObjectName && filter.name != "CategorySignBack") continue;
            var sign = filter.transform;
            float face = sign.TransformPoint(Vector3.up * .25f).y;
            foreach (var deck in ShopDecks.Skip(1))
            {
                if (deck <= face || deck - face > 2f) continue;
                foreach (var side in new[] { -.9f, .9f })
                {
                    var tip = sign.TransformPoint(new Vector3(side, filter.sharedMesh.bounds.max.y, 0f));
                    var probe = new Vector3(tip.x, deck + .12f, tip.z);
                    var hits = Physics.RaycastAll(probe, Vector3.down, .22f, ~0, QueryTriggerInteraction.Ignore);
                    if (hits.Any(h => h.normal.y > .8f && !h.collider.GetComponentInParent<CardShelf>() &&
                        Mathf.Abs(h.point.y - deck) < .03f))
                        Check(tip.y < deck, "cable above walkable floor at " + shelf.name);
                }
            }
            if (filter.sharedMesh.name == "ShortSignCables") shortened++;
        }
        Check(shortened > 0, "serialized co-op cable meshes loaded");
        Record(shortened + " front/back sign meshes shortened under gallery floors");
    }

    IEnumerator WalkGallery()
    {
        GameObject ShopRoot(string name) => SceneManager.GetActiveScene().GetRootGameObjects().SingleOrDefault(r => r.name == name);
        void CheckSolo()
        {
            Check(SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().name == GameScenes.Game && !ShopRoot("Third Floor") && !ShopRoot("Fourth Floor"),
                "single player opens only the original two-floor shop");
            Check(ShopRoot("Ceiling").activeSelf && ShopRoot("Fence_09 (22)").activeSelf &&
                ShopRoot("Fence_09 (36)").activeSelf && ShopRoot("Fence_09 (37)").activeSelf, "original ceiling and railings in single player");
            Check(!FindAnyObjectByType<CoopSceneIdentities>(FindObjectsInactive.Include),
                "no co-op identity map in the single-player scene");
        }
        BeginPhase("single-player shop");
        yield return Enter("solo");
        CheckSolo();
        int shelves = FindObjectsByType<CardShelf>().Length;
        yield return Leave();

        BeginPhase("three-bot shop");
        yield return Enter("coop");
        CheckGallerySignCables();
        var gallery = ShopRoot("Third Floor");
        var wallPrints = new[] { "GlacierRay", "PetalHare", "EclipseOwl", "DuneScarab" };
        var cameraTransform = Camera.main.transform;
        var previousPosition = cameraTransform.position;
        var previousRotation = cameraTransform.rotation;
        var seen = new System.Collections.Generic.HashSet<string>();
        int lowerFrames = 0;
        foreach (var frame in SceneManager.GetActiveScene().GetRootGameObjects().Where(r => r.name.StartsWith("Paintings_wmgwnw_02")))
        {
            var display = frame.GetComponentInChildren<MeshRenderer>();
            var centre = display.bounds.center;
            if (centre.y < 9f)
            {
                Check(!wallPrints.Contains(display.sharedMaterial.name), "original lower floor print");
                lowerFrames++;
                continue;
            }
            string expected = wallPrints[(centre.y > 13.6f ? 2 : 0) + (centre.x > 0f ? 1 : 0)];
            Check(display.sharedMaterial.name == expected && seen.Add(expected), "upper gallery print " + expected);
            cameraTransform.position = centre + Vector3.forward * 2.4f;
            cameraTransform.LookAt(centre);
            SaveBackgroundFrame(ResultPath(expected + ".png"));
        }
        Check(lowerFrames == 5 && seen.SetEquals(wallPrints), "all nine framed shop posters");
        cameraTransform.SetPositionAndRotation(previousPosition, previousRotation);
        Check(SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().name == GameScenes.CoopShop
            && gallery && gallery.activeInHierarchy && FindAnyObjectByType<CoopBotShop>(), "the whole co-op shop and bots load in one scene");
        var fourth = ShopRoot("Fourth Floor");
        var roof = ShopRoot("Shop Roof");
        Check(FindObjectsByType<CoopSceneIdentities>(FindObjectsInactive.Include).Length == 1,
            "co-op shop has its own authored identity map");
        Check(fourth && roof && roof.transform.Find("Ceiling").gameObject.activeInHierarchy &&
            !gallery.transform.Find("Ceiling and lights") && roof.transform.Find("Ceiling").position.y > fourth.transform.position.y,
            "one active roof above four floors");
        float ceilingY = roof.transform.Find("Ceiling").position.y;
        Check(ceilingY - fourth.transform.position.y >= 4.5f, "raised ceiling clears the top gallery");
        var dome = ShopRoot("Camera_9m4m3y").GetComponent<MeshRenderer>().bounds;
        Check(dome.min.y < ceilingY && dome.max.y >= ceilingY, "security dome touches the ceiling");
        foreach (var wall in fourth.transform.Find("Perimeter walls").GetComponentsInChildren<MeshRenderer>())
            Check(wall.bounds.max.y >= ceilingY, wall.name + " meets the raised ceiling");
        var tracks = gallery.transform.Find("Underside track lights");
        var upperTracks = fourth.transform.Find("Underside track lights");
        var originals = SceneManager.GetActiveScene().GetRootGameObjects()
            .Where(r => r.name == "Rooflight_9ecem1" || r.name.StartsWith("Rooflight_9ecem1 (", System.StringComparison.Ordinal)).ToArray();
        Check(tracks && upperTracks && originals.Length == 30 && tracks.childCount == originals.Length && upperTracks.childCount == originals.Length,
            "each deck has the full set of track lights");
        foreach (var original in originals)
        {
            var copy = tracks.Find(original.name);
            var upperCopy = upperTracks.Find(original.name);
            Check(original.activeInHierarchy && copy && copy.gameObject.activeInHierarchy &&
                upperCopy && upperCopy.gameObject.activeInHierarchy && Vector3.Distance(upperCopy.position, copy.position + Vector3.up * 4.244f) < .002f &&
                Quaternion.Angle(copy.rotation, upperCopy.rotation) < .1f &&
                Vector3.Distance(copy.position, original.transform.position + Vector3.up * 4.244f) < .002f &&
                Quaternion.Angle(copy.rotation, original.transform.rotation) < .1f, "track placement for " + original.name);
        }
        Check(!ShopRoot("Ceiling") && !ShopRoot("Fence_09 (22)") && !ShopRoot("Fence_09 (36)") && !ShopRoot("Fence_09 (37)"),
            "co-op has open stairs and no low ceiling");
        Check(FindObjectsByType<CardShelf>().Length == shelves + 79, "exactly 79 additional wall displays");
        var newShelves = new[] { gallery, fourth }.SelectMany(f => f.transform.Find("Japanese wall cabinets")
            .GetComponentsInChildren<CardShelf>()).ToArray();
        Check(newShelves.Length == 79 && newShelves.Select(s => s.CategoryId).Distinct().Count() == 79
            && newShelves.All(s => CardShelfCategories.IsJapanese(s.CategoryId)), "unique Japanese wall cabinets");
        var authoredCards = new[] { gallery.transform.Find("Third-floor Japanese cards"),
            fourth.transform.Find("Fourth-floor Japanese cards"), ShopRoot("Entrance overflow").transform }
            .SelectMany(t => t.GetComponentsInChildren<WorldCard>(true)).ToArray();
        Check(authoredCards.Length == 4780 && authoredCards.All(c => !c.UsesPsaSlab && c.Definition && c.Definition.IsJapanese && c.Definition.FrontTexture)
            && authoredCards.Select(c => c.Definition.DefinitionId).Distinct().Count() == 4780, "one usable Japanese card for every new slot");
        var entranceCards = ShopRoot("Entrance overflow").GetComponentsInChildren<WorldCard>();
        var patches = entranceCards.GroupBy(card => new Vector2Int(Mathf.FloorToInt(card.transform.position.x),
            Mathf.FloorToInt(card.transform.position.z))).ToArray();
        Check(entranceCards.Length == 3007 && patches.Length >= 450 && patches.Max(p => p.Count()) <= 16,
            "ground-floor gallery cards use the shop floor without dense piles");
        var progress = GameProgressCounter.Capture();
        var hud = FindAnyObjectByType<InGameHudView>();
        string CounterText(string name) => hud.transform.Find("Panel_TopLeft/" + name).GetComponent<TMPro.TMP_Text>().text;
        Check(progress.totalCards == 10260 && progress.totalCabinets == 186
            && CounterText("CardsValue").EndsWith(" / " + progress.totalCards)
            && CounterText("ShelvesValue").EndsWith(" / " + progress.totalCabinets),
            "top-left HUD counts loose cards and pack contents once, and all physical cabinets");
        var categories = authoredCards.GroupBy(c => c.ShelfCategoryId).ToDictionary(g => g.Key, g => g.ToArray());
        foreach (var shelf in newShelves)
        {
            var prints=categories[shelf.CategoryId];
            Check(prints.Length == shelf.CountPlaceableSlots() && prints.GroupBy(c => c.ShelfSlotNumber).All(g => g.Count() == 10),
                "ten complete series for " + shelf.CategoryId);
        }
        foreach (Transform section in gallery.transform)
        {
            if (section.name == "Japanese wall cabinets" || section.name == "Third-floor Japanese cards") continue;
            foreach (var renderer in section.GetComponentsInChildren<MeshRenderer>())
                Check(renderer.sharedMaterials.All(m => m) && renderer.GetComponent<MeshFilter>().sharedMesh, "geometry on " + renderer.name);
        }
        var player = FindAnyObjectByType<FirstPersonController>();
        var area = FindAnyObjectByType<ShopDogArea>();
        void CheckJoints(GameObject floor, string stairGroup, float x)
        {
            var group = floor.transform.Find(stairGroup);
            var stair = group.Find("Ladder (" + floor.name + ")/Visual").GetComponent<MeshCollider>();
            var landing = group.Find("Floor_Var01 (Landing tile)");
            var shop = SceneManager.GetActiveScene();
            float top = floor.transform.position.y, bottom = top - 4.244f;
            bool SurfaceAt(float sampleX, float z, float height, System.Predicate<Collider> matches)
            {
                var from = new Vector3(sampleX, height + .12f, z);
                return Physics.RaycastAll(from, Vector3.down, .24f).Any(hit => matches(hit.collider)
                    && hit.normal.y > .99f && Mathf.Abs(hit.point.y - height) < .003f);
            }
            foreach (float across in new[] { x - .90f, x, x + .90f })
            {
                // Sample each side of the visible seam, including both edges of the walking lane.
                Check(SurfaceAt(across, 6.929f, bottom, c => c != stair && c.gameObject.scene == shop && area.IsFootSupport(c))
                    && SurfaceAt(across, 6.919f, bottom, c => c == stair), floor.name + " " + stairGroup + " lower joint at " + across);
                Check(SurfaceAt(across, 2.575f, top, c => c == stair)
                    && SurfaceAt(across, 2.565f, top, c => c.transform == landing), floor.name + " " + stairGroup + " upper joint at " + across);
            }
        }
        foreach (var floor in new[] { gallery, fourth })
        {
            CheckJoints(floor, "Staircase and landing", -5.72f);
            CheckJoints(floor, "East staircase and landing", 9.82f);
        }
        var west = gallery.transform.Find("Staircase and landing");
        var east = gallery.transform.Find("East staircase and landing");
        const string visualPath = "Ladder (Third Floor)/Visual";
        var reference = west.Find(visualPath).GetComponent<MeshFilter>();
        foreach (var group in new[] { west, east })
        {
            bool left = group == west;
            var visual = group.Find(visualPath);
            var shape = visual.GetComponent<MeshCollider>();
            var upper = gallery.transform.Find("Floor_Var01 (Gallery deck)/Gallery tile " + (left ? 3 : 6)).GetComponent<MeshCollider>().bounds;
            var lower = ShopRoot(left ? "Floor_Var01 (18)" : "Floor_Var01 (21)").GetComponent<MeshCollider>().bounds;
            var edge = left ? shape.bounds.min.x : shape.bounds.max.x;
            foreach (var deck in new[] { upper, lower })
            {
                float gap = left ? edge - deck.max.x : deck.min.x - edge;
                Check(gap >= 0 && gap < .005f, $"{group.name} steel-to-deck clearance {gap:F5}");
            }
            Check(reference.sharedMesh == shape.sharedMesh && reference.sharedMesh == visual.GetComponent<MeshFilter>().sharedMesh
                && reference.transform.lossyScale == visual.lossyScale && Quaternion.Angle(reference.transform.rotation, visual.rotation) < .01f
                && reference.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(visual.GetComponent<MeshRenderer>().sharedMaterials),
                group.name + " uses the same finished flight, orientation, materials and walkable mesh");
            Check(shape.bounds.min.y >= lower.max.y - .075f, group.name + " steel ends at the first step");
            var landing = group.Find("Floor_Var01 (Landing tile)").GetComponent<MeshCollider>().bounds;
            foreach (var vertex in shape.sharedMesh.vertices)
            {
                var p = visual.TransformPoint(vertex);
                if (p.z > landing.max.z + .32f) continue;
                Check(p.z >= landing.max.z - .001f && p.y <= landing.max.y + .001f, group.name + " steel finishes at upper landing");
            }
        }
        var capsule = player.GetComponent<CharacterController>();
        player.enabled = false;
        capsule.enabled = false;
        player.transform.SetPositionAndRotation(new Vector3(2.18f, .13f, 1.68f), Quaternion.identity);
        capsule.enabled = true;
        Physics.SyncTransforms();
        IEnumerator Walk(float x, float z, float height)
        {
            var goal = new Vector2(x, z);
            for (int i = 0; i < 650; i++)
            {
                var pos = player.transform.position;
                var delta = goal - new Vector2(pos.x, pos.z);
                if (delta.magnitude < .075f) break;
                var input = player.transform.InverseTransformDirection(new Vector3(delta.x, 0, delta.y).normalized);
                player.ApplyMoveInput(input.x, input.z, 1f / 90f);
                if (i % 8 == 0) yield return null;
            }
            for (int i = 0; i < 35; i++) player.ApplyMoveInput(0, 0, 1f / 90f);
            var end = player.transform.position;
            Record($"walk to ({x}, {z}) stopped at {end:F3}, sole {capsule.bounds.min.y:F3}");
            Check(Vector2.Distance(goal, new Vector2(end.x, end.z)) < .16f && Mathf.Abs(capsule.bounds.min.y - height) < .22f,
                $"walk to {goal} at height {height}");
            if (height > 8f)
                Check(Physics.RaycastAll(end + Vector3.up * .25f, Vector3.down, .65f).Any(hit =>
                    hit.collider.transform.IsChildOf(height > 12f ? fourth.transform : gallery.transform) && area.IsFootSupport(hit.collider)),
                    "upper floor supports remote avatar feet at " + goal);
        }
        void Photo(string name, Vector3 at)
        {
            var camera = Camera.main;
            camera.transform.LookAt(at);
            SaveBackgroundFrame(ResultPath(name+".png"));
        }
        void StairProfiles()
        {
            var camera = Camera.main.transform;
            var position = camera.position;
            var rotation = camera.rotation;
            try
            {
                foreach (bool left in new[] { true, false })
                {
                    Vector3 Point(float x, float y, float z) => new Vector3(left ? x : 4.171f - x, y, z);
                    camera.position = Point(.70f, 2.1f, 2.1f);
                    Photo(left ? "west-stair-profile" : "east-stair-profile", Point(-5.75f, 6.25f, 4.75f));
                }
            }
            finally { camera.SetPositionAndRotation(position, rotation); }
        }
        BeginPhase("walk from ground to the second floor");
        StairProfiles();
        yield return Walk(-3.55f, 1.68f, .06f);
        yield return Walk(-3.55f, 4.64f, .06f);
        Photo("west-stringer-below", new Vector3(-6.36f, 4.20f, 6.87f));
        yield return Walk(-3.55f, 1.68f, .06f);
        yield return Walk(2.18f, 1.68f, .06f);
        yield return Walk(2.18f, 8.05f, 4.304f);
        Photo("second-floor-track-lights", new Vector3(-2.38f, 7.85f, 8.30f));
        yield return Walk(-4.65f, 8.05f, 4.304f);
        Photo("west-stair-joint", new Vector3(-5.72f, 4.44f, 6.67f));
        yield return Walk(-5.72f, 8.05f, 4.304f);
        Photo("second-floor-entrance", new Vector3(-5.7f, 7.3f, 2.1f));
        Photo("ground-floor-card-spread", new Vector3(2.2f, .08f, -4f));
        BeginPhase("climb to the third floor, walk the U and descend");
        yield return Walk(-5.72f, 1.45f, 8.548f);
        Photo("west-stringer-above", new Vector3(-6.63f, 8.39f, 3.09f));
        yield return Walk(-8.10f, 1.45f, 8.548f);
        yield return Walk(-8.10f, -9.0f, 8.548f);
        Photo("third-floor", new Vector3(1.6f, 8.45f, 6.9f));
        yield return Walk(-8.10f, 8.15f, 8.548f);
        yield return Walk(2.18f, 8.15f, 8.548f);
        // The first staircase ends one storey below this railing.
        for (int i = 0; i < 120; i++) player.ApplyMoveInput(0, -1, 1f / 90f);
        Check(player.transform.position.z > 6.8f && capsule.bounds.min.y > 8.3f,"upper railing stops the player");
        yield return Walk(2.18f, 8.15f, 8.548f);
        BeginPhase("walk both staircases between the third and fourth floors");
        foreach (bool fromWest in new[] { true, false })
        {
            float from = fromWest ? -5.72f : 9.82f, to = fromWest ? 9.82f : -5.72f;
            float firstWing = fromWest ? -8.10f : 12.4f, secondWing = fromWest ? 12.4f : -8.10f;
            yield return Walk(from, 8.15f, 8.548f);
            yield return Walk(from, 1.45f, 12.792f);
            yield return Walk(firstWing, 1.45f, 12.792f);
            if (fromWest)
            {
                Photo("fourth-floor", new Vector3(7.5f, 11.75f, 7f));
                Photo("fourth-floor-ceiling", new Vector3(2.25f, ceilingY, -.7f));
            }
            yield return Walk(firstWing, 8.15f, 12.792f);
            yield return Walk(secondWing, 8.15f, 12.792f);
            yield return Walk(secondWing, 1.45f, 12.792f);
            yield return Walk(to, 1.45f, 12.792f);
            yield return Walk(to, 8.15f, 8.548f);
        }
        yield return Walk(12.4f, 8.15f, 8.548f);
        yield return Walk(12.4f, -10f, 8.548f);
        BeginPhase("descend and climb the east staircase through its landing");
        yield return Walk(12.4f, 1.45f, 8.548f);
        yield return Walk(9.82f, 1.45f, 8.548f);
        Photo("east-stringer-above", new Vector3(10.80f, 8.39f, 3.09f));
        yield return Walk(9.82f, 8.05f, 4.304f);
        yield return Walk(8.75f, 8.05f, 4.304f);
        Photo("east-stair-joint", new Vector3(9.82f, 4.44f, 6.67f));
        yield return Walk(9.82f, 8.05f, 4.304f);
        yield return Walk(9.82f, 1.45f, 8.548f);
        yield return Walk(12.4f, 1.45f, 8.548f);
        yield return Walk(12.4f, 8.15f, 8.548f);
        yield return Walk(-8.10f, 8.15f, 8.548f);
        yield return Walk(-8.10f, 1.45f, 8.548f);
        yield return Walk(-5.72f, 1.45f, 8.548f);
        yield return Walk(-5.72f, 8.05f, 4.304f);
        yield return Walk(2.18f, 8.05f, 4.304f);
        yield return Walk(2.18f, 1.68f, .06f);
        yield return Walk(2.18f, -4f, .06f);
        Photo("both-staircases", new Vector3(2.18f, 6.15f, 6.85f));
        yield return Leave();
        BeginPhase("return to single player");
        yield return Enter("solo");
        CheckSolo();
    }
}
#endif
