using Godot;
using CrushDeluxe.Core;
using CrushDeluxe.Units;

namespace CrushDeluxe.UI
{
	/// <summary>
	/// Action menu panel. Shows buttons for every action the active unit
	/// can currently take, greyed out if the unit lacks AP or the action
	/// is not valid in the current game state.
	///
	/// Button signals are connected in the Godot editor to HUD's passthrough
	/// methods (e.g. OnMoveButtonPressed → HUD.OnMoveButtonPressed).
	///
	/// Expected child Button nodes (set via [Export]):
	///   MoveButton, JumpButton, CheckButton, ThrowButton,
	///   OpenDispenserButton, PickUpBallButton,
	///   EndActivationButton, EndTurnButton, CancelButton
	/// </summary>
	public partial class ActionMenuPanel : PanelContainer
	{
		[Export] public Button MoveButton { get; set; }
		[Export] public Button JumpButton { get; set; }
		[Export] public Button CheckButton { get; set; }
		[Export] public Button ThrowButton { get; set; }
		[Export] public Button OpenDispenserButton { get; set; }
		[Export] public Button PickUpBallButton { get; set; }
		[Export] public Button EndActivationButton { get; set; }
		[Export] public Button EndTurnButton { get; set; }
		[Export] public Button CancelButton { get; set; }

		/// <summary>
		/// Refreshes button enabled/disabled states for the given unit.
		/// Called whenever the unit is selected or AP changes.
		/// </summary>
		public void Refresh(Unit unit, BallManager ballManager)
		{
			bool hasAP = unit.Stats.CurrentAP > 0;
			bool isUpright = unit.Stats.IsUpright;
			bool hasBall = unit.Stats.HasBall;
			bool ballLoose = ballManager.State == BallState.Loose &&
							   ballManager.CanPickUpBall(unit);
			bool canCheck = hasAP && isUpright && HasAdjacentEnemy(unit);
			bool canThrow = hasAP && isUpright && hasBall;
			bool canDispenser = hasAP && isUpright &&
							   ballManager.State == BallState.Hidden;

			SetEnabled(MoveButton, hasAP && isUpright);
			SetEnabled(JumpButton, hasAP && isUpright && unit.Stats.JP > 0);
			SetEnabled(CheckButton, canCheck);
			SetEnabled(ThrowButton, canThrow);
			SetEnabled(OpenDispenserButton, canDispenser);
			SetEnabled(PickUpBallButton, hasAP && isUpright && ballLoose);
			SetEnabled(EndActivationButton, true);
			SetEnabled(EndTurnButton, true);
			SetEnabled(CancelButton, true);

			// Only show PickUpBall when the ball is loose nearby.
			PickUpBallButton?.SetVisible(ballLoose);

			// Only show OpenDispenser when ball is still hidden.
			OpenDispenserButton?.SetVisible(
				ballManager.State == BallState.Hidden);

			// Only show Throw when unit has the ball.
			ThrowButton?.SetVisible(hasBall);
		}

		private static void SetEnabled(Button button, bool enabled)
		{
			if (button != null)
				button.Disabled = !enabled;
		}

		/// <summary>
		/// Rough check for whether any adjacent enemy exists.
		/// ArenaGrid is not directly available here — a full check would
		/// require a reference. For now this always returns true, leaving
		/// the Check button enabled whenever the unit has AP. The input
		/// handler will reject invalid targets.
		/// This can be improved by passing ArenaGrid into Refresh().
		/// </summary>
		private static bool HasAdjacentEnemy(Unit unit) => true;
	}
}
