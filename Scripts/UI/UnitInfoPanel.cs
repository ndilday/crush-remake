using CrushDeluxe.Units;
using CrushRemake.Scripts.Units;
using Godot;

namespace CrushDeluxe.UI
{
	/// <summary>
	/// Displays the currently active unit's stats, AP remaining,
	/// prone state, and ball status.
	///
	/// Expected child nodes (set via [Export]):
	///   PlayerNameLabel, SpeciesLabel, APBar/APLabel,
	///   StatGrid (Labels for CH, ST, TG, RF, JP, HD, DG),
	///   StatusLabel, HPBar
	/// </summary>
	public partial class UnitInfoPanel : PanelContainer
	{
		// ------------------------------------------------------------------ //
		//  Exports
		// ------------------------------------------------------------------ //

		[Export] public Label PlayerNameLabel { get; set; }
		[Export] public Label SpeciesLabel { get; set; }
		[Export] public Label APLabel { get; set; }
		[Export] public Label StatusLabel { get; set; }

		// Stat labels
		[Export] public Label CHLabel { get; set; }
		[Export] public Label STLabel { get; set; }
		[Export] public Label TGLabel { get; set; }
		[Export] public Label RFLabel { get; set; }
		[Export] public Label JPLabel { get; set; }
		[Export] public Label HDLabel { get; set; }
		[Export] public Label DGLabel { get; set; }

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		private Unit _unit;

		// ------------------------------------------------------------------ //
		//  Public
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Refreshes all displayed values for the given unit.
		/// Called when a unit is selected or its stats change.
		/// </summary>
		public void Refresh(Unit unit)
		{
			_unit = unit;

			if (unit == null)
			{
				Hide();
				return;
			}

			UnitStats s = unit.Stats;

			SetLabel(PlayerNameLabel, s.PlayerName);
			SetLabel(SpeciesLabel, s.SpeciesName);
			SetLabel(APLabel, $"AP: {s.CurrentAP} / {s.AP}");

			SetLabel(CHLabel, $"CH: {s.CH}");
			SetLabel(STLabel, $"ST: {s.ST}");
			SetLabel(TGLabel, $"TG: {s.TG}");
			SetLabel(RFLabel, $"RF: {s.RF}");
			SetLabel(JPLabel, $"JP: {s.JP}");
			SetLabel(HDLabel, $"HD: {s.HD}");
			SetLabel(DGLabel, $"DG: {s.DG}");

			// Status line
			string status = "";
			if (s.HasBall) status += "[BALL] ";
			if (s.IsKnockedDown) status += "[DOWN] ";
			if (s.IsStunned) status += "[STUNNED] ";
			if (s.IsKnockedOut) status += "[KO] ";
			SetLabel(StatusLabel, status.Trim());

			// Subscribe to stats changes so the panel stays live.
			unit.StatsChanged -= OnStatsChanged; // Avoid double-subscribing.
			unit.StatsChanged += OnStatsChanged;
		}

		private void OnStatsChanged()
		{
			if (_unit != null)
				Refresh(_unit);
		}

		public override void _ExitTree()
		{
			if (_unit != null)
				_unit.StatsChanged -= OnStatsChanged;
		}

		private static void SetLabel(Label label, string text)
		{
			if (label != null)
				label.Text = text;
		}
	}
}
