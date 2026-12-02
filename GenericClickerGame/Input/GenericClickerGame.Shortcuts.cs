using System;
using Microsoft.Xna.Framework.Input;
using GenericClickerGame.Mods;

namespace GenericClickerGame.Menus;

public class Shortcuts
{
    private readonly Upgrades _upgrades;
    private readonly Menu _configMenu;
    private readonly Func<bool> _canOpenConsole;
    private readonly Action _openConsole;
    private readonly Action _openSettings;
    private readonly Action _openAchievements;
    private readonly Action _toggleHitboxDebug;
    private readonly Action _toggleControls;
    private readonly Action _toggleControlsPanel;
    private readonly Action _openEvents;
    private readonly Action _openStatistics;
    private readonly Action _openInfo;
    private readonly Action _openInventory;

    public Shortcuts(
        Upgrades upgrades,
        Menu configMenu,
        Func<bool> canOpenConsole,
        Action openConsole,
        Action openSettings,
        Action openAchievements,
        Action toggleHitboxDebug,
        Action toggleControls,
        Action toggleControlsPanel,
        Action openEvents,
        Action openStatistics,
        Action openInfo,
        Action openInventory)
    {
        _upgrades = upgrades;
        _configMenu = configMenu;
        _canOpenConsole = canOpenConsole;
        _openConsole = openConsole;
        _openSettings = openSettings;
        _openAchievements = openAchievements;
        _toggleHitboxDebug = toggleHitboxDebug;
        _toggleControls = toggleControls;
        _toggleControlsPanel = toggleControlsPanel;
        _openEvents = openEvents;
        _openStatistics = openStatistics;
        _openInfo = openInfo;
        _openInventory = openInventory;

        RegisterGameActions();
    }

    // Diz pro IShortcuts como executar cada acao do jogo, para que mods possam
    // ligar teclas extras a elas (IShortcuts.AddGameAction).
    private void RegisterGameActions()
    {
        IShortcuts.SetGameActionHandler(GameAction.OpenUpgrades, () => _upgrades.HandleUKeyPress(false));
        IShortcuts.SetGameActionHandler(GameAction.PinUpgrades, () => _upgrades.HandleUKeyPress(true));
        IShortcuts.SetGameActionHandler(GameAction.OpenMenu, () => _configMenu.HandleMKeyPress(false));
        IShortcuts.SetGameActionHandler(GameAction.PinMenu, () => _configMenu.HandleMKeyPress(true));
        IShortcuts.SetGameActionHandler(GameAction.ToggleAutoBuy, () => _upgrades.ToggleAutoBuyWorker(), () => _upgrades.AutoBuyWorkerPurchased);
        IShortcuts.SetGameActionHandler(GameAction.OpenSettings, _openSettings);
        IShortcuts.SetGameActionHandler(GameAction.OpenControls, _toggleControls);
        IShortcuts.SetGameActionHandler(GameAction.ToggleControlsPanel, _toggleControlsPanel);
        IShortcuts.SetGameActionHandler(GameAction.OpenAchievements, _openAchievements);
        IShortcuts.SetGameActionHandler(GameAction.OpenEvents, _openEvents);
        IShortcuts.SetGameActionHandler(GameAction.OpenStatistics, _openStatistics);
        IShortcuts.SetGameActionHandler(GameAction.OpenInfo, _openInfo);
        IShortcuts.SetGameActionHandler(GameAction.OpenInventory, _openInventory);
        IShortcuts.SetGameActionHandler(GameAction.OpenConsole, _openConsole, _canOpenConsole);
        IShortcuts.SetGameActionHandler(GameAction.ToggleHitboxDebug, ToggleHitbox);
    }

    private void ToggleHitbox()
    {
        Hitbox.DebugVisible = !Hitbox.DebugVisible;
        _toggleHitboxDebug();
    }

    public void Update(KeyboardState keyboardState, KeyboardState previousKeyboardState)
    {
        // Atalhos registrados por mods (combinacoes que o jogo nao usa, entao nao ha dupla execucao).
        IShortcuts.Dispatch(keyboardState, previousKeyboardState);

        bool Pressed(Keys key) => keyboardState.IsKeyDown(key) && !previousKeyboardState.IsKeyDown(key);

        bool ctrlHeld = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl);

        if (keyboardState.IsKeyDown(Keys.F3) && Pressed(Keys.B))
        {
            ToggleHitbox();
        }

        bool altHeld = keyboardState.IsKeyDown(Keys.LeftAlt) || keyboardState.IsKeyDown(Keys.RightAlt);

        bool shiftDown = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

        if (altHeld && shiftDown && !ctrlHeld && Pressed(Keys.C))
        {
            _toggleControlsPanel();
        }

        if (!ctrlHeld)
        {
            if (Pressed(Keys.U))
            {
                _upgrades.HandleUKeyPress(false);
            }

            if (Pressed(Keys.M))
            {
                _configMenu.HandleMKeyPress(false);
            }

            if (Pressed(Keys.P))
            {
                _upgrades.ToggleAutoBuyWorker();
            }

            return;
        }

        if (Pressed(Keys.U))
        {
            _upgrades.HandleUKeyPress(true);
        }
        else if (Pressed(Keys.M))
        {
            _configMenu.HandleMKeyPress(true);
        }
        else if (Pressed(Keys.T) && _canOpenConsole())
        {
            _openConsole();
        }
        else if (Pressed(Keys.C))
        {
            bool shiftHeld = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

            if (shiftHeld)
            {
                _toggleControls();
            }
            else
            {
                _openSettings();
            }
        }
        else if (Pressed(Keys.A))
        {
            _openAchievements();
        }
        else if (Pressed(Keys.E))
        {
            _openEvents();
        }
        else if (Pressed(Keys.S))
        {
            _openStatistics();
        }
        else if (Pressed(Keys.I))
        {
            bool shiftHeld = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);

            if (shiftHeld)
            {
                _openInventory();
            }
            else
            {
                _openInfo();
            }
        }
    }
}