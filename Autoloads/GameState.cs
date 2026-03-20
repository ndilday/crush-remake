using Godot;
using System;
using System.Collections.Generic;
using CrushDeluxe.Core;
using CrushDeluxe.Units;

namespace CrushDeluxe.Autoloads
{
    /// <summary>
    /// Global singleton autoload providing cross-scene persistent state.
    ///
    /// Owns:
    ///   - Current application phase (menu, match, post-match, league)
    ///   - Pending match settings (teams, arena, ruleset) chosen in menus
    ///   - Reference to the active GameManager once a match is running
    ///   - Player preferences (audio, display)
    ///
    /// Does NOT own match logic, turn state, or anything that resets per-match.
    /// Those live in GameManager, TurnManager, etc.
    ///
    /// Register in Project Settings → Autoloads as "GameState".
    /// Access anywhere via: GetNode&lt;GameState&gt;("/root/GameState")
    /// or via the static Instance property after _Ready() has run.
    /// </summary>
    public partial class GameState : Node
    {
        // ------------------------------------------------------------------ //
        //  Singleton Access
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Static reference set in _Ready(). Valid for the lifetime of the app.
        /// </summary>
        public static GameState Instance { get; private set; }

        // ------------------------------------------------------------------ //
        //  Events
        // ------------------------------------------------------------------ //

        /// <summary>Application phase changed (e.g. menu → match).</summary>
        public event Action<AppPhase> PhaseChanged;

        /// <summary>Match settings were updated in the menu.</summary>
        public event Action<MatchSettings> MatchSettingsChanged;

        // ------------------------------------------------------------------ //
        //  Application Phase
        // ------------------------------------------------------------------ //

        /// <summary>Current phase of the application.</summary>
        public AppPhase CurrentPhase { get; private set; } = AppPhase.MainMenu;

        /// <summary>Transitions to a new application phase.</summary>
        public void SetPhase(AppPhase phase)
        {
            if (CurrentPhase == phase) return;
            CurrentPhase = phase;
            GD.Print($"GameState: phase → {phase}");
            PhaseChanged?.Invoke(phase);
        }

        // ------------------------------------------------------------------ //
        //  Active Match
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Reference to the currently running GameManager.
        /// Null when no match is in progress.
        /// Set by GameManager when it starts, cleared when it ends.
        /// </summary>
        public GameManager ActiveMatch { get; private set; }

        /// <summary>
        /// Called by GameManager.StartMatch() to register itself.
        /// </summary>
        public void RegisterActiveMatch(GameManager manager)
        {
            ActiveMatch = manager;
            manager.MatchEnded += OnMatchEnded;
            SetPhase(AppPhase.Match);
        }

        private void OnMatchEnded(MatchRecord record)
        {
            _lastMatchRecord = record;
            ActiveMatch.MatchEnded -= OnMatchEnded;
            ActiveMatch = null;
            SetPhase(AppPhase.PostMatch);
        }

        /// <summary>
        /// The record from the most recently completed match.
        /// Available in PostMatch phase for results screen and XP display.
        /// </summary>
        public MatchRecord LastMatchRecord => _lastMatchRecord;
        private MatchRecord _lastMatchRecord;

        // ------------------------------------------------------------------ //
        //  Match Settings
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Settings chosen in the pre-match menus. Populated before
        /// transitioning to AppPhase.Match.
        /// </summary>
        public MatchSettings PendingMatch { get; private set; } = new MatchSettings();

        /// <summary>Updates the pending match settings and notifies listeners.</summary>
        public void UpdateMatchSettings(MatchSettings settings)
        {
            PendingMatch = settings;
            MatchSettingsChanged?.Invoke(settings);
        }

        // ------------------------------------------------------------------ //
        //  Player Preferences
        // ------------------------------------------------------------------ //

        public PlayerPreferences Preferences { get; private set; } = new PlayerPreferences();

        /// <summary>
        /// Persists preferences to disk via SaveManager.
        /// Called whenever a preference changes.
        /// </summary>
        public void SavePreferences()
        {
            // SaveManager integration — implemented when SaveManager is written.
            GD.Print("GameState: preferences saved (stub).");
        }

        // ------------------------------------------------------------------ //
        //  Godot Lifecycle
        // ------------------------------------------------------------------ //

        public override void _Ready()
        {
            Instance = this;

            // Persist across scene changes.
            ProcessMode = ProcessModeEnum.Always;

            GD.Print("GameState: initialised.");
        }
    }

    // ------------------------------------------------------------------ //
    //  Supporting Types
    // ------------------------------------------------------------------ //

    /// <summary>
    /// High-level application phase driving scene transitions.
    /// </summary>
    public enum AppPhase
    {
        /// <summary>Main menu — no match running.</summary>
        MainMenu,

        /// <summary>Pre-match setup — team selection, arena selection.</summary>
        PreMatch,

        /// <summary>Match in progress.</summary>
        Match,

        /// <summary>Post-match results screen.</summary>
        PostMatch,

        /// <summary>League management screen.</summary>
        League,
    }

    /// <summary>
    /// Settings chosen before a match starts. Passed to GameManager.StartMatch().
    /// </summary>
    public class MatchSettings
    {
        /// <summary>Names for each of the three teams.</summary>
        public string[] TeamNames { get; set; } = { "Team Alpha", "Team Beta", "Team Gamma" };

        /// <summary>
        /// Species selection per team. Each entry is a list of SpeciesData
        /// resources — one per player on that team's roster.
        /// </summary>
        public List<SpeciesData>[] TeamRosters { get; set; } = {
            new List<SpeciesData>(),
            new List<SpeciesData>(),
            new List<SpeciesData>(),
        };

        /// <summary>
        /// Path to the arena scene to load (e.g. "res://Scenes/Arena/Arena.tscn").
        /// </summary>
        public string ArenaScenePath { get; set; } = "res://Scenes/Arena/Arena.tscn";

        /// <summary>
        /// Path to the XPAwardTable resource to use for this match.
        /// </summary>
        public string XPTablePath { get; set; } = "res://Data/XPTables/Standard.tres";

        /// <summary>Maximum rounds before a draw is declared. 0 = no limit.</summary>
        public int RoundLimit { get; set; } = 16;

        /// <summary>
        /// Control mode for this match.
        /// </summary>
        public MatchControlMode ControlMode { get; set; } = MatchControlMode.Solo;
    }

    /// <summary>
    /// How player input is distributed across the three teams.
    /// </summary>
    public enum MatchControlMode
    {
        /// <summary>One player controls all three teams (debug / solo practice).</summary>
        Solo,

        /// <summary>
        /// Two human players share the keyboard/mouse, taking turns.
        /// One controls team 0, another controls teams 1 and 2.
        /// </summary>
        HotSeat,

        /// <summary>
        /// One human controls team 0, two AI opponents control teams 1 and 2.
        /// </summary>
        VsAI,
    }

    /// <summary>
    /// Player preferences persisted between sessions.
    /// </summary>
    public class PlayerPreferences
    {
        public float MasterVolume { get; set; } = 1.0f;
        public float MusicVolume { get; set; } = 0.8f;
        public float SFXVolume { get; set; } = 1.0f;
        public bool Fullscreen { get; set; } = false;
        public bool ShowGridLines { get; set; } = true;

        /// <summary>
        /// Whether to always show the defender dodge prompt, or
        /// auto-dodge when DG is above a threshold.
        /// </summary>
        public bool AutoDodge { get; set; } = false;
        public int AutoDodgeMinDG { get; set; } = 6;
    }
}