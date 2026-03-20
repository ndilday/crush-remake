using Godot;
using System.Collections.Generic;
using CrushDeluxe.Units;

namespace CrushDeluxe.Arena
{
    /// <summary>
    /// Manages the arena's tile grid: pathfinding, occupancy, threat zones,
    /// jump reachability, and push-back resolution.
    ///
    /// Attach this script to a Node2D in Arena.tscn and wire up the
    /// TileMapLayer reference in the Inspector.
    ///
    /// Coordinate system: all public methods use Vector2I (col, row) grid
    /// coordinates. Conversion to/from world pixels is handled internally.
    /// </summary>
    public partial class ArenaGrid : Node2D
    {
        // ------------------------------------------------------------------ //
        //  Inspector Exports
        // ------------------------------------------------------------------ //

        /// <summary>The TileMapLayer node that drives visual rendering.</summary>
        [Export] public TileMapLayer TileMap { get; set; }

        /// <summary>
        /// Tile size in pixels. Must match the TileSet cell size.
        /// Used for world-space ↔ grid-space conversion.
        /// </summary>
        [Export] public Vector2I TileSize { get; set; } = new Vector2I(64, 64);

        // ------------------------------------------------------------------ //
        //  Private State
        // ------------------------------------------------------------------ //

        // Godot's built-in A* grid — handles standard walk pathfinding.
        private AStarGrid2D _aStar = new AStarGrid2D();

        // Grid dimensions, set when the arena is loaded.
        private int _gridWidth;
        private int _gridHeight;

        // Maps grid cell → the Unit currently occupying it (null if empty).
        private readonly Dictionary<Vector2I, Unit> _occupancy = new();

        // Maps grid cell → true if the tile is a non-traversable obstacle.
        private readonly HashSet<Vector2I> _obstacles = new();

        // Maps grid cell → true if that cell is the hidden goal zone.
        // Only one cell is flagged; it becomes visible when the ball is picked up.
        private Vector2I _goalCell;
        private bool _goalRevealed = false;

        // ------------------------------------------------------------------ //
        //  Initialisation
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Initialises the grid from the TileMapLayer's used rect.
        /// Call this once after the arena scene is loaded, before any units
        /// are placed.
        /// </summary>
        public void Initialise()
        {
            Rect2I usedRect = TileMap.GetUsedRect();
            _gridWidth = usedRect.Size.X;
            _gridHeight = usedRect.Size.Y;

            // Configure A* to match the tile grid.
            _aStar.Region = usedRect;
            _aStar.CellSize = (Vector2)TileSize;
            _aStar.DefaultComputeHeuristic = AStarGrid2D.Heuristic.Manhattan;
            _aStar.DefaultEstimateHeuristic = AStarGrid2D.Heuristic.Manhattan;
            _aStar.DiagonalMode = AStarGrid2D.DiagonalModeEnum.Never;
            _aStar.Update();

            // Mark obstacle tiles as solid in A*.
            BuildObstacleMap();
        }

        /// <summary>
        /// Reads the TileMapLayer for tiles tagged as obstacles and registers
        /// them as solid in the A* grid.
        ///
        /// Expects obstacle tiles to carry a custom data layer named "obstacle"
        /// (bool, true) in the TileSet. Add this layer in the Godot TileSet editor.
        /// </summary>
        private void BuildObstacleMap()
        {
            _obstacles.Clear();

            foreach (Vector2I cell in TileMap.GetUsedCells())
            {
                // GetCustomData returns a Variant; cast to bool safely.
                Variant obstacleData = TileMap.GetCellTileData(cell)
                                              ?.GetCustomData("obstacle")
                                    ?? false;

                if (obstacleData.AsBool())
                {
                    _obstacles.Add(cell);
                    _aStar.SetPointSolid(cell, true);
                }
            }
        }

        // ------------------------------------------------------------------ //
        //  Occupancy
        // ------------------------------------------------------------------ //

        /// <summary>Returns true if the cell has no unit and is not an obstacle.</summary>
        public bool IsCellPassable(Vector2I cell) =>
            !_obstacles.Contains(cell) && !_occupancy.ContainsKey(cell);

        /// <summary>Returns the unit on a cell, or null if the cell is empty.</summary>
        public Unit GetOccupant(Vector2I cell) =>
            _occupancy.TryGetValue(cell, out Unit unit) ? unit : null;

        /// <summary>
        /// Places a unit on the grid and blocks that cell in A*.
        /// Throws if the cell is already occupied.
        /// </summary>
        public void PlaceUnit(Unit unit, Vector2I cell)
        {
            if (_occupancy.ContainsKey(cell))
            {
                GD.PrintErr($"ArenaGrid.PlaceUnit: cell {cell} is already occupied by {_occupancy[cell].Stats.PlayerName}.");
                return;
            }

            _occupancy[cell] = unit;
            unit.GridPosition = cell;
            _aStar.SetPointSolid(cell, true);
            unit.GlobalPosition = GridToWorld(cell);
        }

        /// <summary>
        /// Moves a unit from its current cell to a destination, updating
        /// occupancy and A* solidity. Does NOT deduct AP — the caller is
        /// responsible for that.
        /// </summary>
        public void MoveUnit(Unit unit, Vector2I destination)
        {
            Vector2I origin = unit.GridPosition;

            _occupancy.Remove(origin);
            _aStar.SetPointSolid(origin, false);

            _occupancy[destination] = unit;
            unit.GridPosition = destination;
            _aStar.SetPointSolid(destination, true);

            unit.GlobalPosition = GridToWorld(destination);
        }

        /// <summary>
        /// Removes a unit from the grid entirely (KO, death, or end of match).
        /// </summary>
        public void RemoveUnit(Unit unit)
        {
            Vector2I cell = unit.GridPosition;
            _occupancy.Remove(cell);
            _aStar.SetPointSolid(cell, false);
        }

        // ------------------------------------------------------------------ //
        //  Standard Pathfinding (Walk)
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Returns the shortest walkable path from origin to destination as an
        /// ordered list of grid cells (excluding the origin, including the
        /// destination). Returns an empty list if no path exists.
        ///
        /// Occupied cells are treated as solid for pathfinding, EXCEPT the
        /// destination itself — the caller should validate occupancy separately.
        /// </summary>
        public List<Vector2I> GetWalkPath(Vector2I origin, Vector2I destination)
        {
            // Temporarily unblock the destination so A* can target it.
            bool destinationWasSolid = _aStar.IsPointSolid(destination);
            _aStar.SetPointSolid(destination, false);

            Godot.Collections.Array<Vector2I> rawPath = _aStar.GetIdPath(origin, destination);

            _aStar.SetPointSolid(destination, destinationWasSolid);

            var path = new List<Vector2I>();
            // rawPath[0] is the origin; skip it.
            for (int i = 1; i < rawPath.Count; i++)
                path.Add(rawPath[i]);

            return path;
        }

        /// <summary>
        /// Returns all cells reachable by walking within a given AP budget,
        /// respecting obstacles and occupancy.
        ///
        /// Each step costs 1 AP. The set includes only cells the unit could
        /// end their move on (i.e. unoccupied, non-obstacle).
        /// </summary>
        public HashSet<Vector2I> GetWalkReachable(Vector2I origin, int apBudget)
        {
            var reachable = new HashSet<Vector2I>();
            var frontier = new Queue<(Vector2I cell, int apLeft)>();
            var visited = new HashSet<Vector2I>();

            frontier.Enqueue((origin, apBudget));
            visited.Add(origin);

            while (frontier.Count > 0)
            {
                var (cell, apLeft) = frontier.Dequeue();

                if (apLeft <= 0)
                    continue;

                foreach (Vector2I neighbour in GetCardinalNeighbours(cell))
                {
                    if (visited.Contains(neighbour))
                        continue;

                    visited.Add(neighbour);

                    if (!IsInBounds(neighbour) || _obstacles.Contains(neighbour))
                        continue;

                    // Occupied cells can be passed through but not stopped on.
                    if (!_occupancy.ContainsKey(neighbour))
                        reachable.Add(neighbour);

                    frontier.Enqueue((neighbour, apLeft - 1));
                }
            }

            return reachable;
        }

        // ------------------------------------------------------------------ //
        //  Jump Reachability (JP)
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Returns all cells reachable by jumping, given a JP stat value.
        ///
        /// A jump is a direct leap in a cardinal or diagonal direction,
        /// bypassing intermediate tiles (no DG rolls triggered, no RF reactions
        /// from passed-over units). The unit must land on an empty,
        /// non-obstacle cell. JP governs the maximum leap distance in tiles.
        ///
        /// Prone players (KnockedDown or Stunned) are always transparent to
        /// the ray — any unit can jump over them — but cannot be landed on.
        ///
        /// Upright players block the ray by default, just like walls. Set
        /// canJumpOverPlayers to true for species with that special trait,
        /// allowing the ray to pass through upright players too (landing is
        /// still blocked on any occupied cell).
        ///
        /// Jump costs 1 AP regardless of distance (up to JP tiles).
        /// </summary>
        public HashSet<Vector2I> GetJumpReachable(Vector2I origin, int jp,
                                                   bool canJumpOverPlayers = false)
        {
            var reachable = new HashSet<Vector2I>();

            // All 8 directions: cardinal + diagonal.
            Vector2I[] directions = {
                Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right,
                new Vector2I( 1,  1), new Vector2I(-1,  1),
                new Vector2I( 1, -1), new Vector2I(-1, -1),
            };

            foreach (Vector2I dir in directions)
            {
                for (int dist = 1; dist <= jp; dist++)
                {
                    Vector2I target = origin + dir * dist;

                    if (!IsInBounds(target))
                        break; // Don't keep looking off the edge.

                    bool isWall = _obstacles.Contains(target);
                    bool isOccupied = _occupancy.ContainsKey(target);

                    // Walls always terminate the ray.
                    if (isWall)
                        break;

                    if (isOccupied)
                    {
                        // Occupied cells can never be landed on.
                        // Prone players (KnockedDown or Stunned) are transparent
                        // to the ray — anyone can jump over them — but the cell
                        // still cannot be landed on.
                        // Upright players block the ray unless the species has
                        // the canJumpOverPlayers trait.
                        bool occupantIsProne = !_occupancy[target].Stats.IsUpright;

                        if (occupantIsProne || canJumpOverPlayers)
                            continue; // Ray passes through; can't land here.
                        else
                            break;    // Upright player terminates the ray.
                    }

                    // Empty, in-bounds, non-wall cell — valid landing spot.
                    reachable.Add(target);
                }
            }

            return reachable;
        }

        // ------------------------------------------------------------------ //
        //  Threat Zones (DG / RF)
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Returns all cells adjacent (cardinal only) to any unit belonging
        /// to the given team index. Used to highlight DG roll triggers and
        /// RF reaction opportunities for the other teams.
        /// </summary>
        public HashSet<Vector2I> GetThreatZone(int teamIndex)
        {
            var threatened = new HashSet<Vector2I>();

            foreach (var (cell, unit) in _occupancy)
            {
                if (unit.TeamIndex != teamIndex)
                    continue;

                foreach (Vector2I neighbour in GetCardinalNeighbours(cell))
                {
                    if (IsInBounds(neighbour))
                        threatened.Add(neighbour);
                }
            }

            return threatened;
        }

        /// <summary>
        /// Returns all enemy units (of any team other than friendlyTeamIndex)
        /// that are adjacent to the given cell. Used to determine:
        ///   - How many DG rolls a moving unit must make when leaving a cell.
        ///   - Which enemy units may attempt an RF reaction check.
        /// </summary>
        public List<Unit> GetAdjacentEnemies(Vector2I cell, int friendlyTeamIndex)
        {
            var enemies = new List<Unit>();

            foreach (Vector2I neighbour in GetCardinalNeighbours(cell))
            {
                Unit occupant = GetOccupant(neighbour);
                if (occupant != null && occupant.TeamIndex != friendlyTeamIndex)
                    enemies.Add(occupant);
            }

            return enemies;
        }

        /// <summary>
        /// Returns true if moving from 'origin' to 'destination' requires the
        /// moving unit to leave a threat zone (i.e. origin is adjacent to at
        /// least one enemy unit). If true, a DG roll must be made for each
        /// such adjacent enemy before the move completes.
        /// </summary>
        public bool LeavingThreatZone(Vector2I origin, int friendlyTeamIndex) =>
            GetAdjacentEnemies(origin, friendlyTeamIndex).Count > 0;

        // ------------------------------------------------------------------ //
        //  Push-Back Resolution
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Resolves a push-back: finds the cell one step directly away from
        /// the attacker's position, from the defender's position.
        ///
        /// Returns the push destination if it is valid (in bounds, not an
        /// obstacle, not occupied). Returns null if the defender is against a
        /// wall or blocked — in that case the caller should apply a knockdown
        /// instead (pushed into a wall).
        /// </summary>
        public Vector2I? ResolvePushBack(Vector2I attackerCell, Vector2I defenderCell)
        {
            // Direction is away from the attacker.
            Vector2I delta = defenderCell - attackerCell;
            Vector2I direction = new Vector2I(
                delta.X == 0 ? 0 : (delta.X > 0 ? 1 : -1),
                delta.Y == 0 ? 0 : (delta.Y > 0 ? 1 : -1)
            );

            Vector2I pushTarget = defenderCell + direction;

            if (!IsInBounds(pushTarget))
                return null;

            if (_obstacles.Contains(pushTarget) || _occupancy.ContainsKey(pushTarget))
                return null;

            return pushTarget;
        }

        // ------------------------------------------------------------------ //
        //  Goal Zone
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Registers the hidden goal cell. Called by BallManager at match start.
        /// The goal is randomly chosen and kept secret until the ball is picked up.
        /// </summary>
        public void SetGoalCell(Vector2I cell)
        {
            _goalCell = cell;
            _goalRevealed = false;
        }

        /// <summary>
        /// Reveals the goal to all players. Called by BallManager when the
        /// B.A.L.L. is picked up for the first time.
        /// </summary>
        public void RevealGoal()
        {
            _goalRevealed = true;
            EmitSignal("GoalRevealed", _goalCell);
        }

        /// <summary>Returns true if the given cell is the revealed goal zone.</summary>
        public bool IsGoalCell(Vector2I cell) => _goalRevealed && cell == _goalCell;

        // ------------------------------------------------------------------ //
        //  Coordinate Conversion
        // ------------------------------------------------------------------ //

        /// <summary>Converts a grid cell coordinate to world-space pixel position.</summary>
        public Vector2 GridToWorld(Vector2I cell) =>
            new Vector2(cell.X * TileSize.X, cell.Y * TileSize.Y);

        /// <summary>Converts a world-space pixel position to the nearest grid cell.</summary>
        public Vector2I WorldToGrid(Vector2 worldPos) =>
            new Vector2I((int)(worldPos.X / TileSize.X), (int)(worldPos.Y / TileSize.Y));

        // ------------------------------------------------------------------ //
        //  Signals
        // ------------------------------------------------------------------ //

        [Signal] public delegate void GoalRevealedEventHandler(Vector2I goalCell);

        // ------------------------------------------------------------------ //
        //  Private Helpers
        // ------------------------------------------------------------------ //

        private bool IsInBounds(Vector2I cell) =>
            cell.X >= 0 && cell.Y >= 0 && cell.X < _gridWidth && cell.Y < _gridHeight;

        private static readonly Vector2I[] Cardinals = {
            Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right
        };

        private IEnumerable<Vector2I> GetCardinalNeighbours(Vector2I cell)
        {
            foreach (Vector2I dir in Cardinals)
                yield return cell + dir;
        }
    }
}