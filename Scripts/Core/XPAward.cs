using Godot;
using Godot.Collections;

namespace CrushDeluxe.Core
{
    /// <summary>
    /// The stat that receives stat-specific XP from an action.
    /// None means the action only awards general XP.
    /// </summary>
    public enum StatXPTarget
    {
        None,
        AP, CH, ST, TG, RF, JP, HD, DG,
    }

    /// <summary>
    /// A single XP award rule for one MatchEventType.
    ///
    /// Define one XPAward resource per event type you want to reward,
    /// then collect them into an XPAwardTable resource.
    ///
    /// Two XP channels:
    ///   GeneralXP  — added to the unit's total XP pool for level-up purposes.
    ///   StatXP     — added toward improving a specific stat (StatXPTarget).
    ///
    /// Conditional modifiers (e.g. extra XP for a long pass, or only awarding
    /// XP for Stun+ injuries) are expressed via the fields below and evaluated
    /// by MatchStatsCalculator at post-match time.
    /// </summary>
    [GlobalClass]
    public partial class XPAward : Resource
    {
        /// <summary>The event type this rule applies to.</summary>
        [Export] public MatchEventType EventType { get; set; }

        /// <summary>General XP awarded to the primary unit.</summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int GeneralXP { get; set; } = 0;

        /// <summary>
        /// Stat-specific XP awarded to the primary unit.
        /// Goes toward improving StatXPTarget.
        /// </summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int StatXP { get; set; } = 0;

        /// <summary>Which stat the StatXP applies to.</summary>
        [Export] public StatXPTarget StatTarget { get; set; } = StatXPTarget.None;

        /// <summary>
        /// If true, only award XP if the injury severity is Stun or worse.
        /// Applies to InjuryInflicted events — prevents awarding injury XP
        /// for a knockdown that resulted in no injury.
        /// </summary>
        [Export] public bool RequireStunOrWorse { get; set; } = false;

        /// <summary>
        /// Minimum throw distance (in tiles) required to award XP.
        /// Applies to PassCompleted events — rewards long passes more than
        /// short dumps. Set to 0 to award XP for any pass.
        /// </summary>
        [Export(PropertyHint.Range, "0,20,1")]
        public int MinThrowDistance { get; set; } = 0;

        /// <summary>
        /// XP multiplier for long passes. Applied when ThrowDistance >=
        /// LongPassThreshold. Allows distinguishing short vs long pass rewards.
        /// </summary>
        [Export(PropertyHint.Range, "1,5,1")]
        public int LongPassMultiplier { get; set; } = 1;

        /// <summary>
        /// Throw distance at or above which LongPassMultiplier applies.
        /// </summary>
        [Export(PropertyHint.Range, "1,20,1")]
        public int LongPassThreshold { get; set; } = 4;

        /// <summary>
        /// Also award this XP to the secondary unit (e.g. the catcher on a
        /// PassCompleted, or the victim of an InjuryInflicted).
        /// </summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int SecondaryGeneralXP { get; set; } = 0;

        /// <summary>Stat XP for the secondary unit.</summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int SecondaryStatXP { get; set; } = 0;

        /// <summary>Stat target for secondary unit's stat XP.</summary>
        [Export] public StatXPTarget SecondaryStatTarget { get; set; } = StatXPTarget.None;
    }

    /// <summary>
    /// Collection of XPAward rules for a full match.
    /// Create one XPAwardTable .tres asset per ruleset (e.g. "Standard",
    /// "Hardcore", "Rookie League") and assign it to GameManager.
    /// </summary>
    [GlobalClass]
    public partial class XPAwardTable : Resource
    {
        [Export] public string TableName { get; set; } = "Standard";

        /// <summary>Per-event XP rules. One entry per MatchEventType to reward.</summary>
        [Export] public Array<XPAward> Awards { get; set; } = new();

        // --- Match-level awards (applied once per unit at match end) ---

        /// <summary>General XP awarded to every unit on the winning team.</summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int WinBonus { get; set; } = 50;

        /// <summary>General XP awarded to every unit that was not KO'd or killed.</summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int SurvivalBonus { get; set; } = 20;

        /// <summary>General XP awarded to the Most Valuable Player.</summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int MVPBonus { get; set; } = 75;

        /// <summary>General XP awarded to the Most Exciting Player.</summary>
        [Export(PropertyHint.Range, "0,1000,1")]
        public int MEPBonus { get; set; } = 50;

        /// <summary>
        /// Weights for MVP score: touchdowns, passes completed, injuries caused.
        /// MVP = (touchdowns * TDWeight) + (passes * PassWeight) + (injuries * InjuryWeight)
        /// </summary>
        [Export] public int MVPTouchdownWeight { get; set; } = 10;
        [Export] public int MVPPassWeight { get; set; } = 3;
        [Export] public int MVPInjuryWeight { get; set; } = 2;

        /// <summary>
        /// Weights for MEP score: touchdowns, passes, injuries inflicted.
        /// Intentionally similar to MVP but can be tuned to favour different play.
        /// MEP = (touchdowns * TDWeight) + (passes * PassWeight) + (injuries * InjuryWeight)
        /// </summary>
        [Export] public int MEPTouchdownWeight { get; set; } = 5;
        [Export] public int MEPPassWeight { get; set; } = 4;
        [Export] public int MEPInjuryWeight { get; set; } = 5;

        /// <summary>
        /// Looks up the award rule for a given event type.
        /// Returns null if no rule is defined for that type.
        /// </summary>
        public XPAward GetAward(MatchEventType eventType)
        {
            foreach (XPAward award in Awards)
                if (award.EventType == eventType)
                    return award;
            return null;
        }
    }
}