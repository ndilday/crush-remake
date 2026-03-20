using Godot;
using System.Collections.Generic;
using CrushDeluxe.Input;

namespace CrushDeluxe.Arena
{
	/// <summary>
	/// Sits between raw Godot mouse input and PlayerInputHandler.
	/// Handles three responsibilities:
	///
	///   1. Mouse → grid cell translation
	///      Converts screen-space mouse clicks to grid coordinates and
	///      forwards them to PlayerInputHandler.OnCellClicked().
	///
	///   2. Hover highlight
	///      Tracks the mouse position each frame and highlights the cell
	///      currently under the cursor.
	///
	///   3. Overlay drawing
	///      Listens to PlayerInputHandler.ReachableCellsChanged and
	///      TargetCellsChanged to draw coloured tile overlays showing
	///      movement range and valid targets.
	///
	/// Attach to a Node2D in Arena.tscn that sits above the TileMapLayer
	/// but below the UI CanvasLayer. Wire ArenaGrid and InputHandler
	/// in the Inspector.
	///
	/// Overlay rendering uses Godot's _Draw() system — call QueueRedraw()
	/// whenever the overlay sets change.
	/// </summary>
	public partial class ArenaInputLayer : Node2D
	{
		// ------------------------------------------------------------------ //
		//  Exports
		// ------------------------------------------------------------------ //

		[Export] public ArenaGrid ArenaGrid { get; set; }
		[Export] public PlayerInputHandler InputHandler { get; set; }

		/// <summary>Tile size in pixels — must match ArenaGrid.TileSize.</summary>
		[Export] public Vector2I TileSize { get; set; } = new Vector2I(64, 64);

		// Overlay colours
		[Export]
		public Color ReachableColor { get; set; } =
			new Color(0.2f, 0.6f, 1.0f, 0.35f);   // Blue tint — walkable

		[Export]
		public Color TargetColor { get; set; } =
			new Color(1.0f, 0.3f, 0.2f, 0.45f);   // Red tint  — check/throw targets

		[Export]
		public Color HoverColor { get; set; } =
			new Color(1.0f, 1.0f, 1.0f, 0.25f);   // White tint — hovered cell

		[Export]
		public Color DispenserHighlightColor { get; set; } =
			new Color(1.0f, 0.85f, 0.1f, 0.5f);   // Yellow — dispenser targets

		// ------------------------------------------------------------------ //
		//  State
		// ------------------------------------------------------------------ //

		private HashSet<Vector2I> _reachableCells = new();
		private HashSet<Vector2I> _targetCells = new();
		private Vector2I _hoveredCell = new Vector2I(-1, -1);
		private bool _mouseInBounds = false;

		// ------------------------------------------------------------------ //
		//  Lifecycle
		// ------------------------------------------------------------------ //

		public override void _Ready()
		{
			if (InputHandler == null)
			{
				GD.PushError("ArenaInputLayer: InputHandler is not assigned.");
				return;
			}

			InputHandler.ReachableCellsChanged += OnReachableCellsChanged;
			InputHandler.TargetCellsChanged += OnTargetCellsChanged;
			InputHandler.StateChanged += OnInputStateChanged;
		}

		public override void _ExitTree()
		{
			if (InputHandler == null) return;
			InputHandler.ReachableCellsChanged -= OnReachableCellsChanged;
			InputHandler.TargetCellsChanged -= OnTargetCellsChanged;
			InputHandler.StateChanged -= OnInputStateChanged;
		}

		// ------------------------------------------------------------------ //
		//  Input
		// ------------------------------------------------------------------ //

		public override void _UnhandledInput(InputEvent inputEvent)
		{
			if (inputEvent is InputEventMouseButton mouseButton)
			{
				if (mouseButton.ButtonIndex == MouseButton.Left &&
					mouseButton.Pressed)
				{
					Vector2I cell = WorldToGrid(GetGlobalMousePosition());
					InputHandler?.OnCellClicked(cell);
					GetViewport().SetInputAsHandled();
				}
			}

			if (inputEvent is InputEventMouseMotion mouseMotion)
			{
				_mouseInBounds = true;
				Vector2I cell = WorldToGrid(GetGlobalMousePosition());
				if (cell != _hoveredCell)
				{
					_hoveredCell = cell;
					QueueRedraw();
				}
			}
		}

		public override void _Input(InputEvent inputEvent)
		{
			// Right-click cancels current action.
			if (inputEvent is InputEventMouseButton mouseButton &&
				mouseButton.ButtonIndex == MouseButton.Right &&
				mouseButton.Pressed)
			{
				InputHandler?.OnCancelPressed();
				GetViewport().SetInputAsHandled();
			}
		}

		// ------------------------------------------------------------------ //
		//  InputHandler Event Handlers
		// ------------------------------------------------------------------ //

		private void OnReachableCellsChanged(HashSet<Vector2I> cells)
		{
			_reachableCells = cells;
			QueueRedraw();
		}

		private void OnTargetCellsChanged(HashSet<Vector2I> cells)
		{
			_targetCells = cells;
			QueueRedraw();
		}

		private void OnInputStateChanged(InputState state)
		{
			// Clear overlays when returning to idle or unit-selected states.
			if (state == InputState.Idle || state == InputState.UnitSelected)
			{
				_reachableCells.Clear();
				_targetCells.Clear();
				QueueRedraw();
			}
		}

		// ------------------------------------------------------------------ //
		//  Overlay Drawing
		// ------------------------------------------------------------------ //

		public override void _Draw()
		{
			// Draw reachable cell overlay.
			foreach (Vector2I cell in _reachableCells)
				DrawCellRect(cell, ReachableColor);

			// Draw target cell overlay (drawn on top of reachable).
			foreach (Vector2I cell in _targetCells)
				DrawCellRect(cell, TargetColor);

			// Draw hover highlight (drawn on top of everything).
			if (_mouseInBounds && _hoveredCell.X >= 0)
				DrawCellRect(_hoveredCell, HoverColor);
		}

		/// <summary>
		/// Draws a filled rectangle over a single grid cell.
		/// </summary>
		private void DrawCellRect(Vector2I cell, Color color)
		{
			Vector2 worldPos = GridToWorld(cell);
			var rect = new Rect2(worldPos, new Vector2(TileSize.X, TileSize.Y));
			DrawRect(rect, color);

			// Draw a slightly darker border.
			Color border = new Color(color.R * 0.7f, color.G * 0.7f,
									 color.B * 0.7f, color.A + 0.2f);
			DrawRect(rect, border, filled: false, width: 1.5f);
		}

		// ------------------------------------------------------------------ //
		//  Coordinate Conversion
		// ------------------------------------------------------------------ //

		/// <summary>
		/// Converts a world-space position to the grid cell it falls in.
		/// Accounts for this node's own transform so the layer can be
		/// offset within the scene without breaking coordinate conversion.
		/// </summary>
		private Vector2I WorldToGrid(Vector2 worldPos)
		{
			// Convert to local space first in case this node is offset.
			Vector2 local = ToLocal(worldPos);
			return new Vector2I(
				Mathf.FloorToInt(local.X / TileSize.X),
				Mathf.FloorToInt(local.Y / TileSize.Y));
		}

		private Vector2 GridToWorld(Vector2I cell) =>
			new Vector2(cell.X * TileSize.X, cell.Y * TileSize.Y);
	}
}
