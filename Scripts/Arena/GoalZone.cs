using Godot;
using CrushDeluxe.Core;
using CrushDeluxe.Units;

namespace CrushDeluxe.Arena
{
	/// <summary>
	/// Visual scene node representing the goal zone on the arena.
	///
	/// The goal cell is chosen randomly at match start and kept hidden
	/// until the B.A.L.L. is picked up for the first time. This node
	/// starts invisible and plays a reveal animation when ArenaGrid
	/// emits GoalRevealed.
	///
	/// All goal logic (cell tracking, score detection) lives in ArenaGrid
	/// and BallManager. This node is purely visual and audio.
	///
	/// Animations expected on AnimationPlayer:
	///   "hidden"  — default invisible/subtle state before reveal
	///   "reveal"  — plays once when the goal is revealed
	///   "active"  — looping state after reveal (glowing, pulsing, etc.)
	///   "scored"  — plays when a touchdown is scored here
	///
	/// Attach to a Node2D in Arena.tscn. Position is set at runtime via
	/// Initialise() — do not set position manually in the scene.
	/// </summary>
	public partial class GoalZone : Node2D
	{
		// ------------------------------------------------------------------ //
		//  Exports
		// ------------------------------------------------------------------ //

		[Export] public AnimationPlayer AnimationPlayer { get; set; }
		[Export] public AudioStreamPlayer2D AudioPlayer { get; set; }

		[Export] public AudioStream SoundReveal { get; set; }
		[Export] public AudioStream SoundScored { get; set; }

		/// <summary>Tile size in pixels — used to position the node on the grid.</summary>
		[Export] public Vector2I TileSize { get; set; } = new Vector2I(64, 64);

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		public bool IsRevealed { get; private set; } = false;
		public Vector2I GoalCell { get; private set; }

		private ArenaGrid _arenaGrid;
		private BallManager _ballManager;

		// ------------------------------------------------------------------ //
		//  Lifecycle
		// ------------------------------------------------------------------ //

		public override void _Ready()
		{
			// Start hidden — position is unknown until Initialise() is called.
			Visible = false;
			PlayAnimation("hidden");
		}

		/// <summary>
		/// Called by the arena scene after ArenaGrid and BallManager are ready.
		/// Subscribes to the GoalRevealed Godot signal on ArenaGrid, and to
		/// the BallScored C# event on BallManager.
		/// </summary>
		public void Initialise(ArenaGrid arenaGrid, BallManager ballManager)
		{
			_arenaGrid = arenaGrid;
			_ballManager = ballManager;

			// GoalRevealed is kept as a Godot signal (deferred emission) so
			// the visual reveal happens cleanly after all state has settled.
			_arenaGrid.Connect("GoalRevealed",
				Callable.From<Vector2I>(OnGoalRevealed));

			_ballManager.BallScored += OnBallScored;
		}

		public override void _ExitTree()
		{
			if (_arenaGrid != null)
				_arenaGrid.Disconnect("GoalRevealed",
					Callable.From<Vector2I>(OnGoalRevealed));

			if (_ballManager != null)
				_ballManager.BallScored -= OnBallScored;
		}

		// ------------------------------------------------------------------ //
		//  Event Handlers
		// ------------------------------------------------------------------ //

		private void OnGoalRevealed(Vector2I goalCell)
		{
			GoalCell = goalCell;
			IsRevealed = true;

			// Move this node to the goal cell's world position.
			GlobalPosition = new Vector2(
				goalCell.X * TileSize.X,
				goalCell.Y * TileSize.Y);

			Visible = true;
			PlayAnimation("reveal");
			PlaySound(SoundReveal);
		}

		private void OnBallScored(Unit unit, int teamIndex)
		{
			PlayAnimation("scored");
			PlaySound(SoundScored);
		}

		// ------------------------------------------------------------------ //
		//  Post-animation transition
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Called by AnimationPlayer at the end of the reveal animation.
		/// Connect in editor: AnimationPlayer → animation_finished → GoalZone.
		/// </summary>
		public void OnAnimationFinished(StringName animName)
		{
			if (animName == "reveal")
				PlayAnimation("active");
		}

		// ------------------------------------------------------------------ //
		//  Private Helpers
		// ------------------------------------------------------------------ //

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
	}
}
