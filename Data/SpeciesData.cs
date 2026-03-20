using Godot;
using Godot.Collections;

namespace CrushDeluxe.Units
{
    /// <summary>
    /// Godot Resource describing a playable alien species.
    /// Create one .tres file per species in /Data/Species/ and populate
    /// all fields in the Godot Inspector.
    ///
    /// [GlobalClass] makes this type available in the editor's "Create Resource"
    /// dialog, so designers can author species without touching code.
    /// </summary>
    [GlobalClass]
    public partial class SpeciesData : Resource
    {
        // ------------------------------------------------------------------ //
        //  Identity
        // ------------------------------------------------------------------ //

        /// <summary>Display name shown in UI (e.g. "Vorn Crushers", "Zeth Raiders").</summary>
        [Export] public string SpeciesName { get; set; } = "Unknown Species";

        /// <summary>Short flavour description shown on the team select screen.</summary>
        [Export(PropertyHint.MultilineText)]
        public string Description { get; set; } = "";

        // ------------------------------------------------------------------ //
        //  Base Stats (Crush Deluxe)
        // All of these feed directly into UnitStats.FromSpeciesData().
        // Individual players may improve these through skill unlocks.
        // ------------------------------------------------------------------ //

        /// <summary>Action Points — number of actions available per activation.</summary>
        [Export(PropertyHint.Range, "1,8,1")]
        public int BaseAP { get; set; } = 4;

        /// <summary>Check — skill at blocking/tackling adjacent opponents. Used in opposed CH roll.</summary>
        [Export(PropertyHint.Range, "1,10,1")]
        public int BaseCH { get; set; } = 3;

        /// <summary>Strength — used as the attacker's stat in post-knockdown injury rolls (vs TG).</summary>
        [Export(PropertyHint.Range, "1,10,1")]
        public int BaseST { get; set; } = 3;

        /// <summary>Toughness — used as the defender's stat in post-knockdown injury rolls (vs ST).</summary>
        [Export(PropertyHint.Range, "1,10,1")]
        public int BaseTG { get; set; } = 3;

        /// <summary>Reflex — triggers a free check attempt when an opponent enters an adjacent tile.</summary>
        [Export(PropertyHint.Range, "1,10,1")]
        public int BaseRF { get; set; } = 3;

        /// <summary>Jump — number of tiles that can be leaped over in a single move action.</summary>
        [Export(PropertyHint.Range, "1,10,1")]
        public int BaseJP { get; set; } = 2;

        /// <summary>Hand — governs B.A.L.L. pickup, catching, and throw accuracy.</summary>
        [Export(PropertyHint.Range, "1,10,1")]
        public int BaseHD { get; set; } = 3;

        /// <summary>
        /// Dodge — two uses: avoiding a free check when leaving a threat zone,
        /// and as an alternative to CH when responding to any check attempt.
        /// </summary>
        [Export(PropertyHint.Range, "1,10,1")]
        public int BaseDG { get; set; } = 3;

        /// <summary>Base hit points before KO/death rolls.</summary>
        [Export(PropertyHint.Range, "1,20,1")]
        public int BaseHitPoints { get; set; } = 10;

        // ------------------------------------------------------------------ //
        //  Roster Rules
        // ------------------------------------------------------------------ //

        /// <summary>Minimum players required to field a legal team.</summary>
        [Export(PropertyHint.Range, "1,11,1")]
        public int MinRosterSize { get; set; } = 6;

        /// <summary>Maximum players allowed on the roster.</summary>
        [Export(PropertyHint.Range, "1,16,1")]
        public int MaxRosterSize { get; set; } = 11;

        /// <summary>Base hiring cost in league credits for a rookie of this species.</summary>
        [Export(PropertyHint.Range, "0,200000,1000")]
        public int BaseHireCost { get; set; } = 50000;

        // ------------------------------------------------------------------ //
        //  Visual & Audio
        // ------------------------------------------------------------------ //

        /// <summary>Sprite sheet used for all units of this species.</summary>
        [Export] public Texture2D UnitSpriteSheet { get; set; }

        /// <summary>Portrait shown on the roster / unit info panel.</summary>
        [Export] public Texture2D SpeciesPortrait { get; set; }

        /// <summary>Team colour used for UI highlights and selection rings.</summary>
        [Export] public Color TeamColor { get; set; } = Colors.White;

        // ------------------------------------------------------------------ //
        //  Special Traits
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Named traits that modify combat resolution behaviour.
        /// These are string keys looked up in the SkillRegistry at runtime.
        /// Examples: "Regeneration", "Thick Skull", "Leap", "Foul Appearance".
        /// </summary>
        [Export] public Array<string> InherentTraits { get; set; } = new();

        /// <summary>
        /// Skills available for purchase/unlock through XP progression.
        /// Ordered from cheapest to most expensive.
        /// </summary>
        [Export] public Array<string> AvailableSkills { get; set; } = new();

        // ------------------------------------------------------------------ //
        //  Utility
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Validates that this SpeciesData is fully configured.
        /// Call during editor tooling or at startup to catch missing assets.
        /// </summary>
        public bool IsValid(out string error)
        {
            if (string.IsNullOrWhiteSpace(SpeciesName))
            {
                error = "SpeciesName is empty.";
                return false;
            }
            if (MinRosterSize > MaxRosterSize)
            {
                error = $"MinRosterSize ({MinRosterSize}) exceeds MaxRosterSize ({MaxRosterSize}).";
                return false;
            }
            if (UnitSpriteSheet == null)
            {
                error = $"Species '{SpeciesName}' has no UnitSpriteSheet assigned.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public override string ToString()
        {
            return $"SpeciesData[{SpeciesName}] "
                 + $"AP:{BaseAP} CH:{BaseCH} ST:{BaseST} TG:{BaseTG} "
                 + $"RF:{BaseRF} JP:{BaseJP} HD:{BaseHD} DG:{BaseDG} "
                 + $"HP:{BaseHitPoints} Cost:{BaseHireCost:N0}cr";
        }
    }
}