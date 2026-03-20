using Godot;
using CrushDeluxe.Core;

namespace CrushDeluxe.UI
{
    /// <summary>
    /// Displays the result of a resolved check, including rolls, outcome,
    /// and any injury results. Auto-hides after a short delay (managed by HUD).
    /// </summary>
    public partial class CheckResultPanel : PanelContainer
    {
        [Export] public Label OutcomeLabel { get; set; }
        [Export] public Label RollsLabel { get; set; }
        [Export] public Label InjuryLabel { get; set; }

        public void Refresh(CheckResult result)
        {
            if (result.DodgeSucceeded)
            {
                SetLabel(OutcomeLabel, "DODGED!");
                SetLabel(RollsLabel,
                    $"DG {result.DodgeStat} + {result.DodgeRoll} = {result.DodgeScore} " +
                    $"(need {CombatResolver.DodgeThreshold})");
                SetLabel(InjuryLabel, "");
                return;
            }

            string rollsText = "";
            if (result.DodgeMode == DodgeAttemptMode.AttemptDodge)
                rollsText = $"Dodge failed: {result.DodgeStat}+{result.DodgeRoll}=" +
                            $"{result.DodgeScore} | ";

            rollsText += $"({result.AttackerStat}+{result.AttackerRoll}) - " +
                         $"({result.DefenderStat}+{result.DefenderRoll}) = {result.Score}";

            SetLabel(OutcomeLabel, result.Outcome.ToString().ToUpper());
            SetLabel(RollsLabel, rollsText);

            string injuryText = "";
            if (result.AttackerInjury.HasEffect)
                injuryText += $"Attacker: {result.AttackerInjury.Severity}  ";
            if (result.DefenderInjury.HasEffect)
                injuryText += $"Defender: {result.DefenderInjury.Severity}";
            SetLabel(InjuryLabel, injuryText.Trim());
        }

        private static void SetLabel(Label label, string text)
        {
            if (label != null) label.Text = text;
        }
    }
}