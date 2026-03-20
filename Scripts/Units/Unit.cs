using CrushDeluxe.Units;
using CrushRemake.Scripts.Units;
using Godot;
using System;

namespace CrushDeluxe.Units
{
	/// <summary>
	/// Scene node representing a single player unit on the arena pitch.
	///
	/// Unit owns the runtime UnitStats instance and exposes position,
	/// team membership, and visual state. It does not contain game logic —
	/// all resolution (movement, checks, injuries) is handled by the
	/// manager classes (ArenaGrid, TurnManager, CombatResolver).
	///
	/// Attach this script to Unit.tscn. Each species variant scene
	/// (e.g. Vorn.tscn) should inherit from Unit.tscn and override
	/// the sprite/animation child nodes only.
	/// </summary>
	public partial class Unit : Node2D
	{
		// ------------------------------------------------------------------ //
		//  Inspector Exports
		// ------------------------------------------------------------------ //

		/// <summary>
		/// The species definition this unit was created from.
		/// Set this in the Inspector or via Initialise() at spawn time.
		/// </summary>
		[Export] public SpeciesData Species { get; set; }

		/// <summary>
		/// Index of the team this unit belongs to (0, 1, or 2 in a
		/// three-team match). Used by ArenaGrid and TurnManager to
		/// distinguish friend from foe.
		/// </summary>
		[Export] public int TeamIndex { get; set; } = 0;

		// ------------------------------------------------------------------ //
		//  Child Node References
		// ------------------------------------------------------------------ //

		/// <summary>Sprite node — swap the texture per species.</summary>
		[Export] public AnimatedSprite2D Sprite { get; set; }

		/// <summary>
		/// Selection/highlight ring shown when this unit is active or targeted.
		/// </summary>
		[Export] public Node2D SelectionRing { get; set; }

		// ------------------------------------------------------------------ //
		//  Runtime State
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Live stats for this unit. Populated by Initialise().
		/// All reads and writes during a match go through here.
		/// </summary>
		public UnitStats Stats { get; private set; }

		/// <summary>
		/// Current grid position in arena tile coordinates.
		/// Kept in sync by ArenaGrid — do not set this directly.
		/// </summary>
		public Vector2I GridPosition { get; set; }

		/// <summary>
		/// Whether this unit has been selected by the active player this turn.
		/// </summary>
		public bool IsSelected { get; private set; } = false;

		/// <summary>
		/// Whether this unit has completed all actions this activation and
		/// cannot act again until the next turn. Set by TurnManager.
		/// </summary>
		public bool HasActivated { get; set; } = false;

		// ------------------------------------------------------------------ //
		//  Events
		// ------------------------------------------------------------------ //

		/// <summary>Fired when this unit's stats change (HP, AP, prone state).</summary>
		public event Action StatsChanged;

		/// <summary>Fired when this unit is selected or deselected.</summary>
		public event Action<bool> SelectionChanged;

		/// <summary>Fired when this unit picks up or drops the B.A.L.L.</summary>
		public event Action<bool> BallStateChanged;

		// ------------------------------------------------------------------ //
		//  Initialisation
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Initialises this unit from a SpeciesData resource and a player name.
		/// Call this immediately after adding the unit to the scene tree,
		/// before placing it on the grid.
		/// </summary>
		public void Initialise(SpeciesData species, string playerName, int teamIndex)
		{
			Species = species;
			TeamIndex = teamIndex;
			Stats = UnitStats.FromSpeciesData(species, playerName);

			UpdateVisuals();
		}

		// ------------------------------------------------------------------ //
		//  Selection
		// ------------------------------------------------------------------ //

		public void Select()
		{
			IsSelected = true;
			if (SelectionRing != null)
				SelectionRing.Visible = true;
			SelectionChanged?.Invoke(true);
		}

		public void Deselect()
		{
			IsSelected = false;
			if (SelectionRing != null)
				SelectionRing.Visible = false;
			SelectionChanged?.Invoke(false);
		}

		// ------------------------------------------------------------------ //
		//  AP Management
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Spends AP for an action. Returns true if there was enough AP,
		/// false if the action cannot be afforded. Does not allow going
		/// below zero.
		/// </summary>
		public bool SpendAP(int amount)
		{
			if (Stats.CurrentAP < amount)
				return false;

			Stats.CurrentAP -= amount;
			StatsChanged?.Invoke();
			return true;
		}

		/// <summary>
		/// Called by TurnManager at the start of this unit's activation.
		/// Delegates to UnitStats.ResetForActivation() which handles the
		/// KnockedDown/Stunned state transitions.
		/// </summary>
		public void BeginActivation()
		{
			HasActivated = false;
			Stats.ResetForActivation();
			StatsChanged?.Invoke();
		}

		/// <summary>
		/// Called by TurnManager when this unit's activation ends (either
		/// by choice or because AP is exhausted).
		/// </summary>
		public void EndActivation()
		{
			HasActivated = true;
			Stats.CurrentAP = 0;
			StatsChanged?.Invoke();
		}

		// ------------------------------------------------------------------ //
		//  Ball State
		// ------------------------------------------------------------------ //

		/// <summary>Gives this unit the B.A.L.L. Called by BallManager.</summary>
		public void PickUpBall()
		{
			Stats.HasBall = true;
			UpdateVisuals();
			BallStateChanged?.Invoke(true);
		}

		/// <summary>Removes the B.A.L.L. from this unit. Called by BallManager.</summary>
		public void DropBall()
		{
			Stats.HasBall = false;
			UpdateVisuals();
			BallStateChanged?.Invoke(false);
		}

		// ------------------------------------------------------------------ //
		//  Prone State — convenience setters for CombatResolver
		// ------------------------------------------------------------------ //

		/// <summary>Sets the unit prone (knocked down). Emits StatsChanged.</summary>
		public void KnockDown()
		{
			Stats.ProneState = ProneState.KnockedDown;
			UpdateVisuals();
			StatsChanged?.Invoke();
		}

		/// <summary>Sets the unit prone and stunned. Emits StatsChanged.</summary>
		public void Stun()
		{
			Stats.ProneState = ProneState.Stunned;
			UpdateVisuals();
			StatsChanged?.Invoke();
		}

		/// <summary>
		/// Knocks this unit out and removes them from the match.
		/// ArenaGrid.RemoveUnit() should be called immediately after this.
		/// </summary>
		public void KnockOut()
		{
			Stats.IsKnockedOut = true;
			Stats.ProneState = ProneState.Upright;
			Stats.HasBall = false;
			Visible = false;
			StatsChanged?.Invoke();
		}

		/// <summary>
		/// Marks this unit as dead (permanent league consequence).
		/// KnockOut() should be called first to remove them from the pitch.
		/// </summary>
		public void Die()
		{
			Stats.IsDead = true;
			StatsChanged?.Invoke();
		}

		// ------------------------------------------------------------------ //
		//  Visuals
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Syncs the sprite animation state to the current UnitStats.
		/// Called after any state change that affects appearance.
		/// </summary>
		private void UpdateVisuals()
		{
			if (Sprite == null)
				return;

			if (Stats.IsKnockedOut || Stats.IsDead)
			{
				Sprite.Play("ko");
				return;
			}

			if (Stats.IsStunned || Stats.IsKnockedDown)
			{
				Sprite.Play("prone");
				return;
			}

			if (Stats.HasBall)
			{
				Sprite.Play("carry");
				return;
			}

			Sprite.Play("idle");
		}

		// ------------------------------------------------------------------ //
		//  Godot Lifecycle
		// ------------------------------------------------------------------ //

		public override void _Ready()
		{
			// If Species was set via the Inspector rather than Initialise(),
			// bootstrap stats now.
			if (Species != null && Stats == null)
				Stats = UnitStats.FromSpeciesData(Species, Name);

			if (SelectionRing != null)
				SelectionRing.Visible = false;
		}

		public override string ToString() =>
			Stats != null ? Stats.ToString() : $"Unit[{Name}] (uninitialised)";
	}
}
