using Godot;
using System;
using CrushDeluxe.Core;
using CrushDeluxe.Units;

namespace CrushDeluxe.Arena
{
	/// <summary>
	/// Scene node representing a B.A.L.L. dispenser on the arena.
	///
	/// Each Dispenser registers its grid cell with BallManager at startup.
	/// When opened by a unit, BallManager drives the outcome — this node
	/// only handles the visual and audio response.
	///
	/// Animations expected on the AnimationPlayer:
	///   "idle"        — default looping idle state (lights blinking, etc.)
	///   "open_ball"   — ball found, dispenser opens and ejects the ball
	///   "open_trap"   — wrong dispenser, electrocution flash
	///   "opened"      — static post-open state (dispenser spent)
	///
	/// Attach to Dispenser.tscn. Place instances in Arena.tscn and set
	/// GridPosition in the Inspector for each one.
	/// </summary>
	public partial class Dispenser : Node2D
	{
		// ------------------------------------------------------------------ //
		//  Exports
		// ------------------------------------------------------------------ //

		/// <summary>
		/// This dispenser's position in arena grid coordinates.
		/// Must be set in the Inspector for each dispenser instance.
		/// </summary>
		[Export] public Vector2I GridPosition { get; set; }

		[Export] public AnimationPlayer AnimationPlayer { get; set; }
		[Export] public AudioStreamPlayer2D AudioPlayer { get; set; }

		[Export] public AudioStream SoundBallFound { get; set; }
		[Export] public AudioStream SoundTrap { get; set; }
		[Export] public AudioStream SoundIdle { get; set; }

		// ------------------------------------------------------------------ //
		//  Events
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Fired when this dispenser has been opened (either outcome).
		/// The arena scene uses this to refresh the input handler's
		/// dispenser target list.
		/// </summary>
		public event Action<Dispenser> Opened;

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		public bool HasBeenOpened { get; private set; } = false;

		private BallManager _ballManager;

		// ------------------------------------------------------------------ //
		//  Lifecycle
		// ------------------------------------------------------------------ //

		public override void _Ready()
		{
			PlayAnimation("idle");
		}

		/// <summary>
		/// Called by the arena scene after BallManager is initialised.
		/// Subscribes to relevant BallManager events.
		/// </summary>
		public void Initialise(BallManager ballManager)
		{
			_ballManager = ballManager;
			_ballManager.BallPickedUp += OnBallPickedUp;
			_ballManager.UnitElectrocuted += OnUnitElectrocuted;
		}

		public override void _ExitTree()
		{
			if (_ballManager == null) return;
			_ballManager.BallPickedUp -= OnBallPickedUp;
			_ballManager.UnitElectrocuted -= OnUnitElectrocuted;
		}

		// ------------------------------------------------------------------ //
		//  BallManager Event Handlers
		// ------------------------------------------------------------------ //

		private void OnBallPickedUp(Unit carrier)
		{
			// Only react if the ball was picked up from this dispenser's cell.
			if (carrier.GridPosition != GridPosition) return;
			if (HasBeenOpened) return;

			MarkOpened();
			PlayAnimation("open_ball");
			PlaySound(SoundBallFound);
		}

		private void OnUnitElectrocuted(Unit unit, InjuryResult injury)
		{
			// Only react if the unit was electrocuted at this dispenser's cell.
			if (unit.GridPosition != GridPosition) return;
			if (HasBeenOpened) return;

			MarkOpened();
			PlayAnimation("open_trap");
			PlaySound(SoundTrap);
		}

		// ------------------------------------------------------------------ //
		//  Public Queries
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Returns true if a unit at the given grid position can interact
		/// with this dispenser (adjacent or on the cell, not yet opened).
		/// </summary>
		public bool IsInteractableBy(Vector2I unitCell) =>
			!HasBeenOpened &&
			Mathf.Abs(unitCell.X - GridPosition.X) <= 1 &&
			Mathf.Abs(unitCell.Y - GridPosition.Y) <= 1;

		// ------------------------------------------------------------------ //
		//  Private Helpers
		// ------------------------------------------------------------------ //

		private void MarkOpened()
		{
			HasBeenOpened = true;
			Opened?.Invoke(this);
		}

		private void PlayAnimation(string animName)
		{
			if (AnimationPlayer == null) return;
			if (AnimationPlayer.HasAnimation(animName))
				AnimationPlayer.Play(animName);
		}

		private void PlaySound(AudioStream stream)
		{
			if (AudioPlayer == null || stream == null) return;
			AudioPlayer.Stream = stream;
			AudioPlayer.Play();
		}

		// ------------------------------------------------------------------ //
		//  Post-animation: transition to spent state
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Called by AnimationPlayer signal at the end of open_ball or
		/// open_trap animations. Transitions to the static opened state.
		/// Connect this in the Godot editor: AnimationPlayer → animation_finished.
		/// </summary>
		public void OnAnimationFinished(StringName animName)
		{
			if (animName == "open_ball" || animName == "open_trap")
				PlayAnimation("opened");
		}
	}
}
