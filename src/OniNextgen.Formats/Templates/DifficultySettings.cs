using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

public enum Difficulty
{
    Easy, Normal, Hard,
}

/// <summary>
/// One difficulty's factors (ai.md §4.5, R-Difficulty): melee notice chance, block chance, dodge chance, weapon
/// inaccuracy (OniSplit "WeaponAccuracyFactors"; higher = worse aim), enemy health and player health multipliers.
/// </summary>
public sealed record DifficultyFactors(float MeleeNotice, float BlockChance, float DodgeChance, float WeaponInaccuracy,
    float EnemyHealth, float PlayerHealth)
{
    public static readonly DifficultyFactors Normal = new(1, 1, 1, 1, 1, 1);
}

/// <summary>
/// The difficulty part of <c>ONGSgame_settings</c>: six float[3] columns (easy, normal, hard) from 0xAB8: notice 0xAB8,
/// block 0xAC4, dodge 0xAD0, weapon inaccuracy 0xADC, enemy health 0xAE8, player health 0xAF4.
/// </summary>
public static class DifficultySettings
{
    public const int FactorsOffset = 0xAB8;

    public static IReadOnlyDictionary<Difficulty, DifficultyFactors> Read(InstanceFile level0)
    {
        if (!level0.TryFind(GameSettingsSounds.InstanceName, out int index))
            throw new OniFormatException(level0.FileName, $"{GameSettingsSounds.InstanceName} is missing");
        var r = new InstanceReader(new InstanceRef(level0, index), GameSettingsSounds.Id);
        var f = new float[6, 3];
        for (int factor = 0; factor < 6; factor++)
            for (int d = 0; d < 3; d++) f[factor, d] = r.ReadSingle(FactorsOffset + 12 * factor + 4 * d);
        return Enum.GetValues<Difficulty>().ToDictionary(d => d, d =>
            new DifficultyFactors(f[0, (int)d], f[1, (int)d], f[2, (int)d], f[3, (int)d], f[4, (int)d], f[5, (int)d]));
    }
}
