using Godot;

namespace CrushDeluxe.UI
{
	/// <summary>
	/// Displays the three team scores and current round number.
	/// </summary>
	public partial class ScorePanel : PanelContainer
	{
		[Export] public Label RoundLabel { get; set; }
		[Export] public Label Team0Label { get; set; }
		[Export] public Label Team1Label { get; set; }
		[Export] public Label Team2Label { get; set; }

		private Label[] _teamLabels;

		public override void _Ready()
		{
			_teamLabels = new[] { Team0Label, Team1Label, Team2Label };
		}

		public void RefreshRound(int roundNumber)
		{
			if (RoundLabel != null)
				RoundLabel.Text = $"Round {roundNumber}";
		}

		public void RefreshScore(int teamIndex, int score, string teamName)
		{
			if (_teamLabels == null || teamIndex < 0 || teamIndex >= _teamLabels.Length)
				return;
			if (_teamLabels[teamIndex] != null)
				_teamLabels[teamIndex].Text = $"{teamName}: {score}";
		}
	}
}
