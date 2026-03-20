using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using CrushDeluxe.Autoloads;
using CrushDeluxe.Core;
using CrushDeluxe.Units;
using CrushDeluxe.Input;

namespace CrushDeluxe.Arena
{
	/// <summary>
	/// Root script for Arena.tscn. Owns the startup sequence that wires
	/// all manager nodes together and starts the match.
	///
	/// Startup order (enforced in _Ready):
	///   1. ArenaGrid.Initialise()
	///   2. Collect Dispenser node cells
	///   3. BallManager.Initialise()
	///   4. Initialise each Dispenser with BallManager
	///   5. Spawn units and place on grid
	///   6. Register teams with GameManager
	///   7. GoalZone.Initialise()
	///   8. Configure PlayerInputHandler
	///   9. Register GameManager with GameState
	///  10. GameManager.StartMatch()
	///
	/// All node references are wired via [Export] in the Godot Inspector.
	/// </summary>
	public partial class ArenaScene : Node2D
	{
		// ------------------------------------------------------------------ //
		//  Exports — Manager Nodes
		// ------------------------------------------------------------------ //

		[Export] public GameManager GameManager { get; set; }
		[Export] public TurnManager TurnManager { get; set; }
		[Export] public BallManager BallManager { get; set; }
		[Export] public ArenaGrid ArenaGrid { get; set; }
		[Export] public PlayerInputHandler InputHandler { get; set; }
		[Export] public GoalZone GoalZone { get; set; }

		// ------------------------------------------------------------------ //
		//  Exports — Unit Spawn Points
		// Three spawn point arrays, one per team.
		// Each entry is a Node2D whose position determines the spawn cell.
		// ------------------------------------------------------------------ //

		[Export] public Node2D[] Team0SpawnPoints { get; set; } = Array.Empty<Node2D>();
		[Export] public Node2D[] Team1SpawnPoints { get; set; } = Array.Empty<Node2D>();
		[Export] public Node2D[] Team2SpawnPoints { get; set; } = Array.Empty<Node2D>();

		/// <summary>
		/// Packed scene for a generic unit. The arena uses this as the base;
		/// species-specific visuals are applied after spawn via SpeciesData.
		/// </summary>
		[Export] public PackedScene UnitScene { get; set; }

		// ------------------------------------------------------------------ //
		//  Godot Lifecycle
		// ------------------------------------------------------------------ //

		public override void _Ready()
		{
			MatchSettings settings = GameState.Instance?.PendingMatch
								  ?? new MatchSettings();

			RunStartupSequence(settings);
		}

		// ------------------------------------------------------------------ //
		//  Startup Sequence
		// ------------------------------------------------------------------ //

		private void RunStartupSequence(MatchSettings settings)
		{
			// 1. Initialise the arena grid.
			ArenaGrid.Initialise();

			// 2. Collect dispenser cells from child Dispenser nodes.
			List<Vector2I> dispenserCells = CollectDispenserCells();

			// 3. Initialise BallManager with the grid and dispenser list.
			BallManager.Initialise(dispenserCells, ArenaGrid);

			// 4. Initialise each Dispenser node with BallManager.
			InitialiseDispensers();

			// 5. Spawn units for all three teams.
			Node2D[][] spawnPoints = { Team0SpawnPoints, Team1SpawnPoints, Team2SpawnPoints };
			List<Unit>[] rosters = SpawnAllTeams(settings, spawnPoints);

			// 6. Register teams with GameManager.
			for (int i = 0; i < TurnManager.TeamCount; i++)
				GameManager.RegisterTeam(i, settings.TeamNames[i], rosters[i]);

			// 7. Initialise GoalZone.
			GoalZone.Initialise(ArenaGrid, BallManager);

			// 8. Configure PlayerInputHandler.
			ConfigureInputHandler(settings);

			// 9. Register with GameState — sets phase to Match.
			GameState.Instance?.RegisterActiveMatch(GameManager);

			// 10. Start the match — must be last.
			GameManager.StartMatch(dispenserCells);
		}

		// ------------------------------------------------------------------ //
		//  Dispenser Collection
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Finds all Dispenser child nodes in the scene tree and returns
		/// their grid positions as a list.
		/// </summary>
		private List<Vector2I> CollectDispenserCells()
		{
			var cells = new List<Vector2I>();

			foreach (Node node in GetTree().GetNodesInGroup("dispensers"))
			{
				if (node is Dispenser dispenser)
					cells.Add(dispenser.GridPosition);
			}

			if (cells.Count == 0)
				GD.PushWarning("ArenaScene: no Dispenser nodes found in group 'dispensers'. " +
							   "Add dispensers to the 'dispensers' group in the Godot editor.");

			return cells;
		}

		/// <summary>
		/// Calls Initialise() on every Dispenser node in the scene.
		/// </summary>
		private void InitialiseDispensers()
		{
			foreach (Node node in GetTree().GetNodesInGroup("dispensers"))
			{
				if (node is Dispenser dispenser)
					dispenser.Initialise(BallManager);
			}
		}

		// ------------------------------------------------------------------ //
		//  Unit Spawning
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Spawns all three teams from MatchSettings rosters and places them
		/// on the grid at their respective spawn points.
		/// Returns the spawned unit lists per team.
		/// </summary>
		private List<Unit>[] SpawnAllTeams(MatchSettings settings, Node2D[][] spawnPoints)
		{
			var rosters = new List<Unit>[TurnManager.TeamCount];

			for (int teamIndex = 0; teamIndex < TurnManager.TeamCount; teamIndex++)
			{
				rosters[teamIndex] = SpawnTeam(
					teamIndex,
					settings.TeamNames[teamIndex],
					settings.TeamRosters[teamIndex],
					spawnPoints[teamIndex]);
			}

			return rosters;
		}

		/// <summary>
		/// Spawns a single team's units, places them on the grid, and returns
		/// the unit list.
		/// </summary>
		private List<Unit> SpawnTeam(int teamIndex, string teamName,
									  List<SpeciesData> speciesRoster,
									  Node2D[] spawnPoints)
		{
			var units = new List<Unit>();

			if (UnitScene == null)
			{
				GD.PushError("ArenaScene: UnitScene is not assigned. Cannot spawn units.");
				return units;
			}

			int count = Mathf.Min(speciesRoster.Count, spawnPoints.Length);

			if (speciesRoster.Count > spawnPoints.Length)
				GD.PushWarning($"ArenaScene: team {teamIndex} ({teamName}) has " +
							   $"{speciesRoster.Count} units but only {spawnPoints.Length} " +
							   $"spawn points. Extra units will not be spawned.");

			for (int i = 0; i < count; i++)
			{
				SpeciesData species = speciesRoster[i];
				Vector2I cell = ArenaGrid.WorldToGrid(spawnPoints[i].GlobalPosition);
				string unitName = $"{teamName}_{species.SpeciesName}_{i}";

				Unit unit = UnitScene.Instantiate<Unit>();
				AddChild(unit);
				unit.Initialise(species, unitName, teamIndex);
				ArenaGrid.PlaceUnit(unit, cell);
				units.Add(unit);
			}

			GD.Print($"ArenaScene: spawned {units.Count} unit(s) for team {teamIndex} ({teamName}).");
			return units;
		}

		// ------------------------------------------------------------------ //
		//  Input Handler Configuration
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Sets ControlledTeam on the PlayerInputHandler based on MatchControlMode.
		/// Also wires the DispenserCells list so ShowDispenserTargets() works
		/// (resolves gap #4 from the gaps list).
		/// </summary>
		private void ConfigureInputHandler(MatchSettings settings)
		{
			switch (settings.ControlMode)
			{
				case MatchControlMode.Solo:
					// One player controls all teams.
					InputHandler.ControlledTeam = -1;
					break;

				case MatchControlMode.HotSeat:
					// Start with team 0; TurnManager.TeamTurnStarted will
					// update ControlledTeam each turn via the handler below.
					InputHandler.ControlledTeam = 0;
					TurnManager.TeamTurnStarted += OnTeamTurnStartedHotSeat;
					break;

				case MatchControlMode.VsAI:
					// Human controls team 0; AI handles 1 and 2.
					InputHandler.ControlledTeam = 0;
					break;
			}

			// Wire dispenser cells into the input handler (resolves gap #4).
			InputHandler.SetDispenserCells(
				GetTree().GetNodesInGroup("dispensers")
						 .OfType<Dispenser>()
						 .Select(d => d.GridPosition)
						 .ToHashSet());

			// Wire match-end to clean up hot-seat subscription if needed.
			GameManager.MatchEnded += _ =>
			{
				if (settings.ControlMode == MatchControlMode.HotSeat)
					TurnManager.TeamTurnStarted -= OnTeamTurnStartedHotSeat;
			};
		}

		private void OnTeamTurnStartedHotSeat(int teamIndex)
		{
			// In hot-seat mode each team is controlled by whoever is at the
			// keyboard. Simply update the controlled team index each turn.
			InputHandler.ControlledTeam = teamIndex;
			GD.Print($"ArenaScene: hot-seat — team {teamIndex}'s turn. Pass the keyboard.");
		}

		// ------------------------------------------------------------------ //
		//  Cleanup
		// ------------------------------------------------------------------ //

		public override void _ExitTree()
		{
			// TurnManager subscription cleaned up above via MatchEnded lambda,
			// but guard here in case the scene is removed before match ends.
			TurnManager.TeamTurnStarted -= OnTeamTurnStartedHotSeat;
		}
	}
}
