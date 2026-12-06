/// <summary>
/// Every translatable UI string is referenced by one of these keys. Keep them grouped by screen
/// so the translator hand-off CSV stays readable.
/// </summary>
public static class LocalizationKeys
{
    public const string CoopTitle = "coop.title";
    public const string CoopCharacterNumber = "coop.character_number";
    public const string CoopBotNumber = "coop.bot_number";
    public const string CoopInviteSteam = "coop.invite_steam";
    public const string CoopCreate = "coop.create";
    public const string CoopPublic = "coop.public";
    public const string CoopPrivate = "coop.private";
    public const string CoopLocked = "coop.locked";
    public const string CoopPassword = "coop.password";
    public const string CoopOptionalPassword = "coop.optional_password";
    public const string CoopJoin = "coop.join";
    public const string CoopWrongPassword = "coop.wrong_password";
    public const string CoopRefresh = "coop.refresh";
    public const string CoopMembers = "coop.members";
    public const string CoopInvite = "coop.invite";
    public const string CoopStart = "coop.start";
    public const string CoopWaitHost = "coop.wait_host";
    public const string CoopLeave = "coop.leave";
    public const string CoopBack = "coop.back";
    public const string CoopOffline = "coop.offline";
    public const string CoopEmpty = "coop.empty";
    public const string CoopWorking = "coop.working";
    public const string CoopRoomUnavailable = "coop.room_unavailable";
    public const string CoopFailed = "coop.failed";
    public const string CoopOverlay = "coop.overlay";
    public const string CoopHostLeft = "coop.host_left";
    public const string CoopDisconnected = "coop.disconnected";
    public const string CoopSkillUpgraded = "coop.skill_upgraded";
    public const string GameCompleteTitle = "game_complete.title";
    public const string GameCompleteMessage = "game_complete.message";
    public const string CoopCompleteTitle = "coop.complete.title";
    public const string CoopCompleteMessage = "coop.complete.message";
    // Main menu buttons
    public const string MenuContinue = "menu.continue";
    public const string MenuNewGame = "menu.new_game";
    public const string MenuLoadGame = "menu.load_game";
    public const string MenuSettings = "menu.settings";
    public const string MenuQuit = "menu.quit";
    public const string MenuFeedback = "menu.feedback";

    // Main menu roadmap panel
    public const string MenuRoadmapTitle = "menu.roadmap.title";
    public const string MenuRoadmapItems = "menu.roadmap.items";
    public const string MenuFollowUs = "menu.follow_us";

    // Load Game screen
    public const string LoadGameTitle = "load.title";
    public const string LoadGameCancel = "load.cancel";
    public const string LoadGameDate = "load.date";
    public const string LoadGamePlayTime = "load.play_time";
    public const string LoadGameCardsPlaced = "load.cards_placed";
    public const string LoadGameShelves = "load.shelves";
    public const string LoadGameEmpty = "load.empty";
    public const string LoadGameManualSaves = "load.manual_saves";
    public const string LoadGameAutosaves = "load.autosaves";
    public const string LoadGameConfirmMessage = "load.confirm_message";
    public const string LoadGameConfirmYes = "load.confirm_yes";
    public const string LoadGameConfirmNo = "load.confirm_no";

    // Save Game screen
    public const string SaveGameTitle = "save.title";
    public const string SaveGameEmptySlot = "save.empty_slot";
    public const string SaveGameNotAvailable = "save.not_available";
    public const string SaveGameDeleteHint = "save.delete";
    public const string SaveGameOverwriteConfirm = "save.overwrite_confirm";
    public const string SaveGameDeleteConfirm = "save.delete_confirm";
    public const string SaveGameSaving = "save.saving";
    public const string SaveGameSaved = "save.saved";
    public const string SaveGameFailed = "save.failed";
    public const string SaveGameAutoName = "save.auto_name";
    public const string SaveGameManualName = "save.manual_name";

    // In-game pause
    public const string PauseBack = "pause.back";
    public const string PauseResume = "pause.resume";
    public const string PauseSave = "pause.save";

    // Loading overlay
    public const string UiLoading = "ui.loading";
    public const string UiLoadingDisclaimer = "ui.loading.disclaimer";

    // World interaction prompts
    public const string PromptPressE = "prompt.press_e";
    public const string PromptPressF = "prompt.press_f";
    public const string PromptPickUp = "prompt.pick_up";
    public const string PromptPlaceCard = "prompt.place_card";
    public const string PromptPlacePsa = "prompt.place_psa";
    public const string PromptOpenPack = "prompt.open_pack";
    public const string PromptCollectCards = "prompt.collect_cards";
    public const string PromptHandFull = "prompt.hand_full";
    public const string PromptHandFullShort = "prompt.hand_full_short";
    public const string PromptNeedHandSlots = "prompt.need_hand_slots";

    // Settings
    public const string SettingsSave = "settings.save";
    public const string SettingsBack = "settings.back";
    public const string SettingsLanguage = "settings.language";
    public const string SettingsResolution = "settings.resolution";
    public const string SettingsFullscreen = "settings.fullscreen";
    public const string SettingsQuality = "settings.quality";
    public const string SettingsFrameRateLimit = "settings.frame_rate_limit";
    public const string SettingsFrameRateDisplayRefresh = "settings.frame_rate_display_refresh";
    public const string SettingsFrameRate30 = "settings.frame_rate_30";
    public const string SettingsFrameRate60 = "settings.frame_rate_60";
    public const string SettingsFov = "settings.fov";
    public const string SettingsSensitivity = "settings.sensitivity";
    public const string SettingsInvertY = "settings.invert_y";
    public const string SettingsInvertX = "settings.invert_x";
    public const string SettingsShowDog = "settings.show_dog";
    public const string HudHideDog = "hud.hide_dog";
    public const string SettingsMaster = "settings.master";
    public const string SettingsMusic = "settings.music";
    public const string SettingsSfx = "settings.sfx";
    public const string SettingsVoiceVolume = "settings.voice_volume";
    public const string SettingsPercent = "settings.percent";
    public const string SettingsQualityLow = "settings.quality_low";
    public const string SettingsQualityMedium = "settings.quality_medium";
    public const string SettingsQualityHigh = "settings.quality_high";

    // First-launch welcome popup
    public const string WelcomeTitle = "welcome.title";
    public const string WelcomeBody = "welcome.body";
    public const string WelcomeStart = "welcome.start";

    // Demo complete popup
    public const string DemoCompleteTitle = "demo_complete.title";
    public const string DemoCompleteBody = "demo_complete.body";
    public const string DemoCompleteWishlist = "demo_complete.wishlist";

    // In-game tutorial hints (inline <sprite name="W"> tags)
    public const string TutorialMove = "tutorial.move";
    public const string TutorialPickup = "tutorial.pickup";
    public const string TutorialDrop = "tutorial.drop";
    public const string TutorialScroll = "tutorial.scroll";
    public const string TutorialZoom = "tutorial.zoom";
    public const string TutorialArrange = "tutorial.arrange";

    // Skill progression, tasks and modal
    public const string SkillsTitle = "skills.title";
    public const string SkillsPoints = "skills.points";
    public const string SkillsInstructions = "skills.instructions";
    public const string SkillsLevel = "skills.level";
    public const string SkillsUpgrade = "skills.upgrade";
    public const string SkillsMax = "skills.max";
    public const string SkillsLocked = "skills.locked";
    public const string SkillsReady = "skills.ready";
    public const string SkillsCooldown = "skills.cooldown";
    public const string SkillsCooldownShort = "skills.cooldown_short";
    public const string SkillsActive = "skills.active";
    public const string SkillsStats = "skills.stats";
    public const string SkillsWait = "skills.wait";
    public const string SkillsAmount = "skills.amount";
    public const string SkillsNext = "skills.next";
    public const string SkillsClose = "skills.close";
    public const string SkillsOpen = "skills.open";
    public const string SkillsTaskTitle = "skills.task_title";
    public const string SkillsTaskRows = "skills.task_rows";
    public const string SkillsTaskUpgrade = "skills.task_upgrade";
    public const string SkillsTaskDone = "skills.task_done";
    public const string SkillsTaskRemainingCards = "skills.task_remaining_cards";
    public const string SkillsAssembleName = "skills.assemble.name";
    public const string SkillsSortName = "skills.sort.name";
    public const string SkillsGuideName = "skills.guide.name";
    public const string SkillsInsightName = "skills.insight.name";
    public const string SkillsAutoshelfName = "skills.autoshelf.name";
    public const string SkillsAssembleDescription = "skills.assemble.description";
    public const string SkillsSortDescription = "skills.sort.description";
    public const string SkillsGuideDescription = "skills.guide.description";
    public const string SkillsInsightDescription = "skills.insight.description";
    public const string SkillsAutoshelfDescription = "skills.autoshelf.description";
}
