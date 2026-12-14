#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

[DefaultExecutionOrder(-1000)]
public partial class CoopShopQaPlayer : MonoBehaviour
{
    static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (Argument("-coop-qa-case") == null)
            return;
        var go = new GameObject("Co-op shop QA");
        DontDestroyOnLoad(go);
        go.AddComponent<CoopShopQaPlayer>();
    }

    string dir, mode, stage, firstError;
    float deadline;
    int peer;
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    string ResultPath(string name) => Path.Combine(dir, name);
    void WriteMarker(string name, string value = "ok")
    {
        string dest = ResultPath(name);
        if (File.Exists(dest))
            return;
        string tmp = dest + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
        File.WriteAllText(tmp, value);
        File.Move(tmp, dest);
    }

    void Record(string text) => File.AppendAllText(ResultPath("events-" + peer + ".txt"), DateTime.UtcNow.ToString("HH:mm:ss") + " " + text + "\n");
    void BeginPhase(string text, float seconds = 120)
    {
        stage = text;
        deadline = Time.realtimeSinceStartup + seconds;
        Record(text);
    }

    static void Check(bool ok, string why)
    {
        if (!ok)
            throw new InvalidOperationException(why);
    }

    static void Invoke(object o, string method, params object[] args) => o.GetType().GetMethod(method, PrivateInstance).Invoke(o, args);
    void Awake()
    {
        mode = Argument("-coop-qa-case");
        dir = Path.GetFullPath(Argument("-coop-qa-dir"));
        peer = int.Parse(Argument("-coop-qa-peer") ?? "1");
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        if (Application.companyName != "OddForge QA Lab" || Application.productName != "CoopShopTestQA" || !Application.isBatchMode || !GameAudioSettings.SilentQa)
        {
            Application.Quit(9);
            return;
        }

        Application.logMessageReceived += ErrorLog;
    }

    void ErrorLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
            firstError ??= message + " " + stack;
    }

    IEnumerator Start()
    {
        var steam = GameObject.Find("Steam Skill Achievements");
        if (steam)
        {
            steam.SetActive(false);
            Destroy(steam);
        }

        var stack = new Stack<IEnumerator>();
        stack.Push(Run());
        BeginPhase("boot");
        while (stack.Count > 0)
        {
            object item = null;
            try
            {
                Check(firstError == null, firstError);
                Check(Time.realtimeSinceStartup < deadline, "timeout at " + stage);
                var it = stack.Peek();
                if (!it.MoveNext())
                {
                    stack.Pop();
                    continue;
                }

                item = it.Current;
                if (item is IEnumerator child)
                {
                    stack.Push(child);
                    continue;
                }
            }
            catch (Exception e)
            {
                WriteMarker("fail-" + peer, stage + " " + e);
                Application.Quit(3);
                yield break;
            }

            yield return item;
        }

        WriteMarker("pass-" + peer, stage);
        Application.Quit(0);
    }

    IEnumerator Run()
    {
        while (!CoopSession.CanEnter)
            yield return null;
        if (mode == "background")
            yield return BackgroundSteps();
        else if (mode == "gallery")
            yield return WalkGallery();
        else if (mode == "aisle")
            yield return GalleryPassing();
        else if (mode == "hands")
            yield return VisibleRemoteHand();
        else if (mode == "render-tour")
            yield return RenderedTour();
        else if (mode == "legacy")
            yield return LegacyRoom();
        else if (mode == "endurance")
            yield return FourFloorEndurance();
        else if (mode == "finish-shop" || mode == "dense-seed")
            yield return FinishFullShop();
        else if (mode == "upper-shop")
            yield return UpperShop();
        else if (mode == "full-shop")
            yield return FullScene();
        else if (mode == "skills")
            yield return SharedShopSkills();
        else if (mode == "dense-join" || mode == "dense-resume")
            yield return DenseRoom();
        else if (mode == "aim-shop")
            yield return ReticleShop();
        else if (mode == "guest-burst")
            yield return GuestBurst();
        else if (mode == "throw-shop")
            yield return ThrowRecovery();
        else if (mode == "busy-empty" || mode == "busy-full")
            yield return BusyShop();
        else if (mode == "store")
            yield return Store();
        else
            yield return RunPeerScenario();
    }

    IEnumerator Enter(string action)
    {
        float start = Time.realtimeSinceStartup;
        while (!CoopSession.CanEnter)
            yield return null;
        var view = FindAnyObjectByType<MainMenuView>();
        if (CoopSession.ShowLobbyOnMenu)
        {
            CoopSession.ShowLobby(false);
            yield return null;
        }

        string field = action == "coop" ? "coopButton" : action == "continue" ? "continueButton" : "newGameButton";
        var button = (Button)typeof(MainMenuView).GetField(field, PrivateInstance).GetValue(view);
        Check(button && button.gameObject.activeInHierarchy && button.IsInteractable(), "menu " + field);
        button.onClick.Invoke();
        double shopLoadSeconds = 0;
        if (action == "coop")
        {
            var lobby = view.transform.Find("Co-op");
            while (!lobby || !lobby.gameObject.activeInHierarchy)
            {
                yield return null;
                lobby = view.transform.Find("Co-op");
            }
            if (CoopSession.Rooms?.Online != true)
            {
                var actions = lobby.GetComponentsInChildren<Button>().Where(b => b.IsInteractable()).Select(Caption).ToArray();
                Check(actions.Length == 2 && actions.Contains(Localization.Get("coop.select_character")) &&
                    actions.Contains(Localization.Get(LocalizationKeys.CoopBack)), "offline lobby offers character and back only");
            }
            double startedAt = Time.realtimeSinceStartupAsDouble;
            CoopBotShop.Begin();
            while (!GameScenes.IsActiveGameScene() || GameSceneLoader.IsLoading)
                yield return null;
            shopLoadSeconds = Time.realtimeSinceStartupAsDouble - startedAt;
        }

        while (!GameScenes.IsActiveGameScene() || GameSceneLoader.IsLoading || !CardInstancedRenderManager.IsGameplayReady || (action == "coop" && CoopShopCards.Active == null))
            yield return null;
        for (int i = 0; i < 5; i++)
            yield return null;
        if (WelcomePopupView.IsWaitingForStart)
        {
            var pop = FindAnyObjectByType<WelcomePopupView>();
            Invoke(pop, "OnStartClicked");
        }

        GamePause.SetPaused(false);
        entry = Time.realtimeSinceStartup - start;
        if (action == "coop")
            Record(FormattableString.Invariant($"co-op menu to interactive {entry:F3}s; test shop start to loading complete {shopLoadSeconds:F3}s"));
    }

    float entry;
    IEnumerator Leave()
    {
        double start = Time.realtimeSinceStartupAsDouble;
        var pause = FindAnyObjectByType<InGamePauseView>(FindObjectsInactive.Include);
        Invoke(pause, "LeaveToMenu");
        while (!CoopSession.CanEnter)
            yield return null;
        for (int i = 0; i < 8; i++)
            yield return null;
        Record("return to menu ms=" + Mathf.RoundToInt((float)((Time.realtimeSinceStartupAsDouble - start) * 1000)));
    }

    static void StandNear(Vector3 near)
    {
        var body = FindAnyObjectByType<FirstPersonController>();
        body.enabled = false;
        body.GetComponent<CharacterController>().enabled = false;
        body.transform.rotation = Quaternion.identity;
        body.transform.position = near - Vector3.forward + Vector3.up * .05f;
        Camera.main.transform.rotation = Quaternion.identity;
        Physics.SyncTransforms();
    }

    readonly List<string> soloIds = new List<string>();
    Vector3 singlePlayerThrow;
    readonly Dictionary<string, List<Vector3>> originalFlights = new Dictionary<string, List<Vector3>>();
    static string SeatKey(Component c) => PersistentId.BuildPathFallback(c.transform) + c.transform.position.ToString("F4");
    IEnumerator CompareFlight(WorldCard card, string label, bool coop, bool toHand)
    {
        var origin = card.transform.position;
        var samples = new List<Vector3>();
        while (toHand ? !card.IsHeld : card.IsFlyingToShelf)
        {
            samples.Add(card.transform.position - origin);
            yield return null;
        }

        samples.Add(card.transform.position - origin);
        Check(samples.Count > 2, label + " did not animate");
        if (!coop)
        {
            originalFlights[label] = samples;
            yield break;
        }

        var reference = originalFlights[label];
        Check(samples.Count == reference.Count, label + " length solo=" + reference.Count + " coop=" + samples.Count);
        float difference = 0;
        for (int i = 0; i < samples.Count; i++)
            difference = Mathf.Max(difference, Vector3.Distance(samples[i], reference[i]));
        Record(label + " samples=" + samples.Count + " max deviation m=" + difference.ToString("F5", CultureInfo.InvariantCulture));
        Check(difference < .015f, label + " differs by " + difference + " m");
    }

    string roomSave, handId;
    int keyIndex;
    string Hash(string path)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)));
    }

    string Inventory()
    {
        var cards = new List<WorldCard>();
        PlayerCardHand.Instance.CopyHeldCards(cards);
        var shelf = FindObjectsByType<CardShelfSlot>().Where(s => s.OccupiedCard).Select(s => SeatKey(s) + "=" + PersistentId.Resolve(s.OccupiedCard)).OrderBy(s => s);
        var slabs = FindObjectsByType<PsaCabinetSlot>().Where(s => s.OccupiedCard).Select(s => SeatKey(s) + "=" + PersistentId.Resolve(s.OccupiedCard)).OrderBy(s => s);
        var packs = FindObjectsByType<WorldBoosterPack>().Select(p => PersistentId.Resolve(p) + "/" + p.PackSet + "/" + string.Join(".", p.PeekPreRolledContents().Select(c => c.DefinitionId))).OrderBy(s => s);
        return string.Join("|", cards.Select(c => PersistentId.Resolve(c)).OrderBy(s => s)) + "\n" + string.Join("|", shelf) + "\n" + string.Join("|", slabs) + "\n" + string.Join("|", packs) + "\n" + JsonUtility.ToJson(MinorSkillProgress.Capture());
    }

    IEnumerator Store()
    {
        BeginPhase("solo menu and card actions");
        yield return Enter("solo");
        yield return ExerciseCardActions(false);
        var h = PlayerCardHand.Instance;
        var spare = FindObjectsByType<WorldCard>().First(c => !c.IsInHand && !c.UsesPsaSlab && !c.GetComponentInParent<CardShelfSlot>() && !c.IsPackReveal && !c.HasActivePhysics);
        StandNear(spare.transform.position);
        Check(h.TryPickup(spare), "solo hand seed");
        while (!spare.IsHeld)
            yield return null;
        handId = PersistentId.Resolve(spare);
        var key = FindObjectsByType<WorldMinorSkillKey>().First(k => k.gameObject.activeInHierarchy);
        keyIndex = key.SkillIndex;
        key.Interact(h.gameObject);
        Check(MinorSkillProgress.HasKey(keyIndex), "solo key seed");
        bool saved = false;
        void Completed(SaveSlotMetadata record)
        {
            if (record.slotId == "manual_0")
                saved = true;
        }

        GameSaveEvents.SaveCompleted += Completed;
        try
        {
            GameSaveManager.Instance.SaveManual("manual_0");
            while (!saved)
                yield return null;
        }
        finally
        {
            GameSaveEvents.SaveCompleted -= Completed;
        }

        while (!SaveFileIO.TryLoadMetadata("manual_0", out _))
            yield return null;
        yield return Leave();
        var path = SaveFileIO.GetSavePath("manual_0");
        var originalHash = Hash(path);
        BeginPhase("solo reference reload");
        yield return Enter("continue");
        string baseline = Inventory();
        var before = new List<WorldCard>();
        PlayerCardHand.Instance.CopyHeldCards(before);
        Check(before.Any(c => PersistentId.Resolve(c) == handId) && MinorSkillProgress.HasKey(keyIndex), "reference restores held card and key");
        File.WriteAllText(ResultPath("solo-reference.txt"), baseline);
        yield return Leave();
        for (int i = 1; i <= 12; i++)
        {
            BeginPhase("room cycle " + i);
            yield return Enter("coop");
            Check(FindObjectsByType<CoopAvatarView>().Length == 3, "three avatars at entry " + i);
            if (i == 1)
            {
                var bot = FindAnyObjectByType<CoopBotShop>();
                var language = Localization.CurrentLanguage;
                var names = bot.GetComponentsInChildren<TextMeshPro>();
                try
                {
                    for (int column = 0; column < GameLanguages.Count; column++)
                    {
                        Localization.SetLanguagePreview((GameLanguage)column);
                        var expected = Enumerable.Range(1, 3).Select(n => Localization.Format(LocalizationKeys.CoopBotNumber, n));
                        Check(names.Length == 3 && names.All(label => label.font == UiMenuFont.Font)
                            && new HashSet<string>(names.Select(label => label.text)).SetEquals(expected), "bot names in " + (GameLanguage)column);
                    }
                    Record("All three bot nameplates matched the localized names and menu font in every language");
                }
                finally { Localization.SetLanguagePreview(language); }
                bot.enabled = false;
                roomSave = ResultPath("isolated-room.json");
                Check(CoopShopCards.Active.UseCheckpoint(roomSave, false), "new room checkpoint");
                yield return ExerciseCardActions(true);
                Check(CoopShopCards.Active.FlushCheckpoint(), "room snapshot");
                bot.enabled = true;
            }
            else if (i == 2)
            {
                Check(CoopShopCards.Active.UseCheckpoint(roomSave, true), "resume separate room");
                Check(FindObjectsByType<PsaCabinetSlot>().Count(s => s.OccupiedCard) >= 2, "room slabs restored");
            }

            yield return Leave();
            Check(CoopShopCards.Active == null && !CoopSession.InShop, "room singleton leaked");
            Check(FindObjectsByType<CoopAvatarView>().Length == 0 && FindObjectsByType<CoopBotShop>().Length == 0, "orphan avatar or bot");
            Check(FindObjectsByType<CoopSpeakingHud>().Length == 0 && GameObject.Find("Player name") == null, "old name or speaker HUD");
            Check(Hash(path) == originalHash, "room overwrote personal manual save");
            var unload = Resources.UnloadUnusedAssets();
            yield return unload;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var memory = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576;
            File.AppendAllText(ResultPath("cycles.csv"), FormattableString.Invariant($"{i},{entry:F3},{memory},{GC.GetTotalMemory(false) / 1048576},{Resources.FindObjectsOfTypeAll<CoopAvatarView>().Count(v => v.gameObject.scene.IsValid())}\n"));
        }

        BeginPhase("solo after twelve rooms");
        yield return Enter("continue");
        string final = Inventory();
        File.WriteAllText(ResultPath("solo-after.txt"), final);
        Check(final == baseline, "solo inventory differs after co-op");
        yield return Leave();
        Check(Hash(path) == originalHash, "manual slot changed");
        Record("solo saves, hands, shelves, pack contents, keys identical");
    }

    IEnumerator ExerciseCardActions(bool coop)
    {
        float step = Time.captureDeltaTime;
        Time.captureDeltaTime = 1f / 60f;
        var hand = PlayerCardHand.Instance;
        var cards = FindObjectsByType<WorldCard>().OrderBy(c => PersistentId.Resolve(c), StringComparer.Ordinal).ToArray();
        var held = new List<WorldCard>();
        WorldCard first = null;
        for (int i = 0; i < 4; i++)
        {
            bool slab = i >= 2;
            bool japanese = i == 3;
            var card = coop ? cards.Single(c => PersistentId.Resolve(c) == soloIds[i]) : cards.First(c => c != first && c.UsesPsaSlab == slab && (!slab || c.IsJapanesePsa == japanese) && !c.IsInHand && !c.HasActivePhysics && !c.GetComponentInParent<CardShelfSlot>() && !c.GetComponentInParent<PsaCabinetSlot>());
            if (!coop)
                soloIds.Add(PersistentId.Resolve(card));
            StandNear(card.transform.position);
            yield return null;
            Check(hand.TryPickup(card), "pickup " + i);
            Check(card.IsFlyingToHand && !card.IsHeld, "pickup must animate " + i);
            yield return CompareFlight(card, "pickup-" + i, coop, true);
            Check(hand.SelectedHeldCard == card, "selected on pickup");
            if (i == 0)
            {
                first = card;
                continue;
            }

            if (i == 1)
            {
                Invoke(hand, "MoveSelection", -1);
                Check(hand.SelectedHeldCard == first, "select previous");
                Check(hand.TryDropSelectedCard(), "throw selected");
                Check(first.HasActivePhysics && !first.IsInHand, "throw has physics");
                Check(hand.SelectedHeldCard == card, "remaining card selection");
                var velocity = first.GetComponent<Rigidbody>().linearVelocity;
                if (coop)
                    Check(Vector3.Distance(singlePlayerThrow, velocity) < .02f, "throw direction or speed changed");
                else
                    singlePlayerThrow = velocity;
                var shelf = FindObjectsByType<CardShelf>().OrderBy(SeatKey, StringComparer.Ordinal).First(s => s.TryFindSkillSlot(card, out _));
                shelf.TryFindSkillSlot(card, out var slot);
                StandNear(slot.transform.position);
                yield return null;
                var r = new Ray(slot.transform.position + Vector3.forward * .1f + Vector3.up * .03f, Vector3.back);
                shelf.SetAimHit(default, r);
                shelf.Interact(hand.gameObject);
                Check(card.IsFlyingToShelf, "regular manual shelf flight");
                yield return CompareFlight(card, "regular-shelf", coop, false);
                Check(card.GetComponentInParent<CardShelfSlot>()?.OccupiedCard == card, "regular seated");
            }
            else
            {
                var slot = FindObjectsByType<PsaCabinetSlot>().OrderBy(SeatKey, StringComparer.Ordinal).First(s => s.IsEmpty && s.IsCorrectPlacement(card));
                slot.GetPlacementPose(out var point, out _);
                StandNear(point);
                yield return null;
                slot.Interact(hand.gameObject);
                Check(card.IsFlyingToShelf, "PSA placement flight");
                yield return CompareFlight(card, japanese ? "PSA-JP" : "PSA-EN", coop, false);
                Check(slot.OccupiedCard == card && card.IsJapanesePsa == japanese, "PSA identity");
            }
        }

        hand.CopyHeldCards(held);
        Check(held.Count == 0, "actions end with empty hand");
        Time.captureDeltaTime = step;
    }
}
#endif
