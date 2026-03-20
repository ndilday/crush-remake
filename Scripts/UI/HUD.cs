using Godot;
using System;
using CrushDeluxe.Core;
using CrushDeluxe.Units;
using CrushDeluxe.Input;
using CrushDeluxe.Autoloads;

namespace CrushDeluxe.UI
{
	/// <summary>
	/// Root HUD node for the arena scene. Owns all sub-panels and
	/// bridges PlayerInputHandler events to the appropriate UI elements.
	///
	/// Sub-panels (all wired via [Export]):
	///   ActionMenuPanel   — action buttons for the active unit
	///   UnitInfoPanel     — active unit stats and AP display
	///   ScorePanel        — team scores and round number
	///   DodgePromptPanel  — defender dodge/stand-firm decision
	///   CheckResultPanel  — post-check roll display
	///   CombatLogPanel    — scrolling event log
	///   TurnIndicator     — whose turn it is
	///
	/// Attach to HUD.tscn as the root script.
	/// Wire PlayerInputHandler, TurnManager, GameManager, and BallManager
	/// in the Inspector.
	/// </summary>
	public partial class HUD : CanvasLayer
	{
		// ------------------------------------------------------------------ //
		//  Exports — Sub-panels
		// ------------------------------------------------------------------ //

		[Export] public ActionMenuPanel ActionMenu { get; set; }
		[Export] public UnitInfoPanel UnitInfo { get; set; }
		[Export] public ScorePanel ScoreDisplay { get; set; }
		[Export] public DodgePromptPanel DodgePrompt { get; set; }
		[Export] public CheckResultPanel CheckResult { get; set; }
		[Export] public CombatLogPanel CombatLog { get; set; }
		[Export] public TurnIndicator TurnIndicator { get; set; }

		// ------------------------------------------------------------------ //
		//  Exports — Game Systems
		// ------------------------------------------------------------------ //

		[Export] public PlayerInputHandler InputHandler { get; set; }
		[Export] public TurnManager TurnManager { get; set; }
		[Export] public GameManager GameManager { get; set; }
		[Export] public BallManager BallManager { get; set; }

		// ------------------------------------------------------------------ //
		//  Lifecycle
		// ------------------------------------------------------------------ //

		public override void _Ready()
		{
			// Wire button signals in code
			ActionMenu.MoveButton.Pressed += OnMoveButtonPressed;
			ActionMenu.JumpButton.Pressed += OnJumpButtonPressed;
			ActionMenu.CheckButton.Pressed += OnCheckButtonPressed;
			ActionMenu.ThrowButton.Pressed += OnThrowButtonPressed;
			ActionMenu.OpenDispenserButton.Pressed += OnOpenDispenserButtonPressed;
			ActionMenu.PickUpBallButton.Pressed += OnPickUpBallButtonPressed;
			ActionMenu.EndActivationButton.Pressed += OnEndActivationButtonPressed;
			ActionMenu.EndTurnButton.Pressed += OnEndTurnButtonPressed;
			ActionMenu.CancelButton.Pressed += OnCancelButtonPressed;

			DodgePrompt.DodgeButton.Pressed += OnDodgeButtonPressed;
			DodgePrompt.StandFirmButton.Pressed += OnStandFirmButtonPressed;
			
			WireInputHandler();
			WireTurnManager();
			WireGameManager();
			WireBallManager();

			// Start with all interactive panels hidden.
			ActionMenu?.Hide();
			DodgePrompt?.Hide();
			CheckResult?.Hide();
		}

		public override void _ExitTree()
		{
			ActionMenu.MoveButton.Pressed -= OnMoveButtonPressed;
			ActionMenu.JumpButton.Pressed -= OnJumpButtonPressed;
			ActionMenu.CheckButton.Pressed -= OnCheckButtonPressed;
			ActionMenu.ThrowButton.Pressed -= OnThrowButtonPressed;
			ActionMenu.OpenDispenserButton.Pressed -= OnOpenDispenserButtonPressed;
			ActionMenu.PickUpBallButton.Pressed -= OnPickUpBallButtonPressed;
			ActionMenu.EndActivationButton.Pressed -= OnEndActivationButtonPressed;
			ActionMenu.EndTurnButton.Pressed -= OnEndTurnButtonPressed;
			ActionMenu.CancelButton.Pressed -= OnCancelButtonPressed;

			DodgePrompt.DodgeButton.Pressed -= OnDodgeButtonPressed;
			DodgePrompt.StandFirmButton.Pressed -= OnStandFirmButtonPressed;
			
			UnwireInputHandler();
			UnwireTurnManager();
			UnwireGameManager();
			UnwireBallManager();
		}

		// ------------------------------------------------------------------ //
		//  Input Handler → HUD
		// ------------------------------------------------------------------ //

		private void WireInputHandler()
		{
			if (InputHandler == null) return;
			InputHandler.StateChanged += OnInputStateChanged;
			InputHandler.UnitSelected += OnUnitSelected;
			InputHandler.UnitDeselected += OnUnitDeselected;
			InputHandler.DefenderDodgePrompt += OnDefenderDodgePrompt;
			InputHandler.CheckResolved += OnCheckResolved;
		}

		private void UnwireInputHandler()
		{
			if (InputHandler == null) return;
			InputHandler.StateChanged -= OnInputStateChanged;
			InputHandler.UnitSelected -= OnUnitSelected;
			InputHandler.UnitDeselected -= OnUnitDeselected;
			InputHandler.DefenderDodgePrompt -= OnDefenderDodgePrompt;
			InputHandler.CheckResolved -= OnCheckResolved;
		}

		private void OnInputStateChanged(InputState state)
		{
			// Show/hide action menu based on state.
			bool showMenu = state == InputState.UnitSelected;
			ActionMenu?.SetVisible(showMenu);

			// Hide dodge prompt unless we're waiting for a decision.
			if (state != InputState.DefenderDodgePending)
				DodgePrompt?.Hide();

			// Update action menu button availability.
			if (showMenu && InputHandler.ActiveUnit != null)
				ActionMenu?.Refresh(InputHandler.ActiveUnit, BallManager);
		}

		private void OnUnitSelected(Unit unit)
		{
			UnitInfo?.Show();
			UnitInfo?.Refresh(unit);
			CombatLog?.AddEntry($"Selected {unit.Stats.PlayerName}");
		}

		private void OnUnitDeselected()
		{
			UnitInfo?.Hide();
			ActionMenu?.Hide();
		}

		private void OnDefenderDodgePrompt(Unit attacker, Unit defender)
		{
			DodgePrompt?.Show();
			DodgePrompt?.Refresh(attacker, defender);

			// Auto-dodge if the preference is set and DG is high enough.
			var prefs = GameState.Instance?.Preferences;
			if (prefs != null && prefs.AutoDodge &&
				defender.Stats.DG >= prefs.AutoDodgeMinDG)
			{
				CombatLog?.AddEntry(
					$"{defender.Stats.PlayerName} auto-dodges (DG {defender.Stats.DG})");
				InputHandler.OnDefenderChoosesDodge();
				return;
			}
		}

		private void OnCheckResolved(CheckResult result)
		{
			CheckResult?.Show();
			CheckResult?.Refresh(result);
			CombatLog?.AddEntry(result.ToString());

			// Auto-hide after a short delay.
			GetTree().CreateTimer(2.5f).Timeout += () => CheckResult?.Hide();
		}

		// ------------------------------------------------------------------ //
		//  TurnManager → HUD
		// ------------------------------------------------------------------ //

		private void WireTurnManager()
		{
			if (TurnManager == null) return;
			TurnManager.TeamTurnStarted += OnTeamTurnStarted;
			TurnManager.UnitActivated += OnUnitActivated;
			TurnManager.UnitActivationSkipped += OnUnitActivationSkipped;
			TurnManager.RoundStarted += OnRoundStarted;
		}

		private void UnwireTurnManager()
		{
			if (TurnManager == null) return;
			TurnManager.TeamTurnStarted -= OnTeamTurnStarted;
			TurnManager.UnitActivated -= OnUnitActivated;
			TurnManager.UnitActivationSkipped -= OnUnitActivationSkipped;
			TurnManager.RoundStarted -= OnRoundStarted;
		}

		private void OnTeamTurnStarted(int teamIndex)
		{
			TurnIndicator?.Refresh(teamIndex, GameManager?.GetTeamName(teamIndex) ?? $"Team {teamIndex}");
			CombatLog?.AddEntry($"--- Team {GameManager?.GetTeamName(teamIndex)} turn ---");
		}

		private void OnUnitActivated(Unit unit)
		{
			UnitInfo?.Show();
			UnitInfo?.Refresh(unit);
			CombatLog?.AddEntry($"{unit.Stats.PlayerName} activates " +
								$"(AP: {unit.Stats.CurrentAP})");
		}

		private void OnUnitActivationSkipped(Unit unit)
		{
			CombatLog?.AddEntry($"{unit.Stats.PlayerName} is stunned — activation skipped.");
		}

		private void OnRoundStarted(int roundNumber)
		{
			ScoreDisplay?.RefreshRound(roundNumber);
			CombatLog?.AddEntry($"=== Round {roundNumber} ===");
		}

		// ------------------------------------------------------------------ //
		//  GameManager → HUD
		// ------------------------------------------------------------------ //

		private void WireGameManager()
		{
			if (GameManager == null) return;
			GameManager.ScoreChanged += OnScoreChanged;
			GameManager.MatchEnded += OnMatchEnded;
		}

		private void UnwireGameManager()
		{
			if (GameManager == null) return;
			GameManager.ScoreChanged -= OnScoreChanged;
			GameManager.MatchEnded -= OnMatchEnded;
		}

		private void OnScoreChanged(int teamIndex, int newScore)
		{
			ScoreDisplay?.RefreshScore(teamIndex, newScore,
				GameManager?.GetTeamName(teamIndex) ?? $"Team {teamIndex}");
			CombatLog?.AddEntry($"SCORE! {GameManager?.GetTeamName(teamIndex)}: {newScore}");
		}

		private void OnMatchEnded(MatchRecord record)
		{
			string result = record.Result.IsDraw
				? "Match ended: Draw!"
				: $"Match ended: {record.Result.TeamNames[record.Result.WinnerIndex]} wins!";

			CombatLog?.AddEntry(result);

			// Hide all interactive panels.
			ActionMenu?.Hide();
			DodgePrompt?.Hide();
			UnitInfo?.Hide();
		}

		// ------------------------------------------------------------------ //
		//  BallManager → HUD
		// ------------------------------------------------------------------ //

		private void WireBallManager()
		{
			if (BallManager == null) return;
			BallManager.BallPickedUp += OnBallPickedUp;
			BallManager.BallDropped += OnBallDropped;
			BallManager.BallScored += OnBallScored;
			BallManager.UnitElectrocuted += OnUnitElectrocuted;
		}

		private void UnwireBallManager()
		{
			if (BallManager == null) return;
			BallManager.BallPickedUp -= OnBallPickedUp;
			BallManager.BallDropped -= OnBallDropped;
			BallManager.BallScored -= OnBallScored;
			BallManager.UnitElectrocuted -= OnUnitElectrocuted;
		}

		private void OnBallPickedUp(Unit carrier) =>
			CombatLog?.AddEntry($"{carrier.Stats.PlayerName} picks up the B.A.L.L.!");

		private void OnBallDropped(Godot.Vector2I cell) =>
			CombatLog?.AddEntry($"B.A.L.L. dropped at {cell}!");

		private void OnBallScored(Unit scorer, int teamIndex) =>
			CombatLog?.AddEntry($"TOUCHDOWN! {scorer.Stats.PlayerName} scores for " +
								$"{GameManager?.GetTeamName(teamIndex)}!");

		private void OnUnitElectrocuted(Unit unit, InjuryResult injury) =>
			CombatLog?.AddEntry($"{unit.Stats.PlayerName} opened a trap! " +
								$"Electrocuted! ({injury.Severity})");

		// ------------------------------------------------------------------ //
		//  HUD Button Passthrough → InputHandler
		// These are called by the sub-panel button signals, connected in
		// the Godot editor.
		// ------------------------------------------------------------------ //

		public void OnMoveButtonPressed() => InputHandler?.OnMovePressed();
		public void OnJumpButtonPressed() => InputHandler?.OnJumpPressed();
		public void OnCheckButtonPressed() => InputHandler?.OnCheckPressed();
		public void OnThrowButtonPressed() => InputHandler?.OnThrowPressed();
		public void OnOpenDispenserButtonPressed() => InputHandler?.OnOpenDispenserPressed();
		public void OnPickUpBallButtonPressed() => InputHandler?.OnPickUpBallPressed();
		public void OnEndActivationButtonPressed() => InputHandler?.OnEndActivationPressed();
		public void OnEndTurnButtonPressed() => InputHandler?.OnEndTurnPressed();
		public void OnCancelButtonPressed() => InputHandler?.OnCancelPressed();
		public void OnDodgeButtonPressed() => InputHandler?.OnDefenderChoosesDodge();
		public void OnStandFirmButtonPressed() => InputHandler?.OnDefenderChoosesStandFirm();
	}
}
