using Godot;
using CrushDeluxe.Units;

namespace CrushDeluxe.UI
{
	/// <summary>
	/// Shown when a defender must decide: attempt dodge (DG roll) or
	/// stand firm (CH roll). Displays both units' relevant stats so
	/// the player can make an informed choice.
	///
	/// DodgeButton and StandFirmButton signals are connected in the editor
	/// to HUD.OnDodgeButtonPressed and HUD.OnStandFirmButtonPressed.
	/// </summary>
	public partial class DodgePromptPanel : PanelContainer
	{
		[Export] public Label PromptLabel { get; set; }
		[Export] public Label AttackerLabel { get; set; }
		[Export] public Label DefenderLabel { get; set; }
		[Export] public Button DodgeButton { get; set; }
		[Export] public Button StandFirmButton { get; set; }

		public void Refresh(Unit attacker, Unit defender)
		{
			if (PromptLabel != null)
				PromptLabel.Text =
					$"{defender.Stats.PlayerName} is being checked by " +
					$"{attacker.Stats.PlayerName}!";

			if (AttackerLabel != null)
				AttackerLabel.Text =
					$"{attacker.Stats.PlayerName}  CH: {attacker.Stats.CH}";

			if (DefenderLabel != null)
				DefenderLabel.Text =
					$"{defender.Stats.PlayerName}  CH: {defender.Stats.CH}  " +
					$"DG: {defender.Stats.DG}";
		}
	}
}
