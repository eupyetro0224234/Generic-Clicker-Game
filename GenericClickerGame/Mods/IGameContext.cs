using System;

namespace GenericClickerGame.Mods;

public interface IGameContext
{
    IBackground Background { get; }
    IUpgrades Upgrades { get; }

    long GetCurrentScore();
    void SetScore(long newScore);

    event EventHandler<EventArgs> OnButtonClicked;
    event EventHandler<EventArgs> OnScoreChanged;
    event EventHandler<EventArgs> OnGameInitialized;
    event EventHandler<EventArgs> OnGameUnloading;
}