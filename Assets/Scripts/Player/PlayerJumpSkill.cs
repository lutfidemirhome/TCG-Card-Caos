/// <summary>
/// Height of the grounded jump, shared by the solo and co-op controllers.
/// </summary>
public static class PlayerJumpSkill
{
    public const float LongJumpHeightMultiplier = 5f;

    public static float HeightMultiplier => MinorSkillProgress.IsUnlocked(MinorSkillProgress.LongJump)
        ? LongJumpHeightMultiplier : 1f;
}
