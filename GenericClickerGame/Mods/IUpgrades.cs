using System;

namespace GenericClickerGame.Mods;

public interface IUpgrades
{
    bool Register(UpgradeDefinition definition);
    bool IsRegistered(string id);
    int GetLevel(string id);
    void SetLevel(string id, int level);
}

public class UpgradeDefinition
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public int BaseCost { get; set; } = 100;
    public int CostPerLevel { get; set; }
    public Func<int, int> CostFunction { get; set; }
    public int MaxLevel { get; set; }
    public double ClickBonusPerLevel { get; set; }
    public double PointsPerSecondPerLevel { get; set; }
    public double AutoClicksPerSecondPerLevel { get; set; }
    public Func<int, double> ClickBonusFunction { get; set; }
    public string Requires { get; set; }
    public int RequiresLevel { get; set; } = 1;
    public Action<int> OnPurchased { get; set; }
}