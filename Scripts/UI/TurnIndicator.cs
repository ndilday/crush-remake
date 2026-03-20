using Godot;

namespace CrushDeluxe.UI
{
	/// <summary>
	/// Displays whose turn it currently is, with a brief flash animation
	/// on turn change. Background colour tints to the active team's colour.
	/// </summary>
	public partial class TurnIndicator : PanelContainer
	{
		[Export] public Label TurnLabel { get; set; }
		[Export] public AnimationPlayer AnimationPlayer { get; set; }

		/// <summary>Background colours per team index.</summary>
		[Export]
		public Color[] TeamColors { get; set; } =
		{
			new Color(0.2f, 0.4f, 0.8f), // Team 0 — blue
			new Color(0.8f, 0.2f, 0.2f), // Team 1 — red
			new Color(0.2f, 0.7f, 0.2f), // Team 2 — green
		};

		public void Refresh(int teamIndex, string teamName)
		{
			if (TurnLabel != null)
				TurnLabel.Text = $"{teamName}'s Turn";

			if (AnimationPlayer != null &&
				AnimationPlayer.HasAnimation("flash"))
				AnimationPlayer.Play("flash");

			if (teamIndex >= 0 && teamIndex < TeamColors.Length)
			{
				var styleBox = new StyleBoxFlat();
				styleBox.BgColor = TeamColors[teamIndex];
				AddThemeStyleboxOverride("panel", styleBox);
			}
		}
	}
}
