using Godot;
using System.Collections.Generic;

namespace CrushDeluxe.UI
{
	/// <summary>
	/// Scrolling log of match events. New entries are appended at the bottom.
	/// </summary>
	public partial class CombatLogPanel : PanelContainer
	{
		[Export] public RichTextLabel LogLabel { get; set; }
		[Export] public ScrollContainer Scroll { get; set; }

		/// <summary>Maximum number of log entries to retain.</summary>
		[Export] public int MaxEntries { get; set; } = 100;

		private readonly List<string> _entries = new();

		public void AddEntry(string text)
		{
			_entries.Add(text);
			if (_entries.Count > MaxEntries)
				_entries.RemoveAt(0);

			if (LogLabel != null)
			{
				LogLabel.Text = string.Join("\n", _entries);

				// Defer the scroll so it runs after the label has reflowed.
				CallDeferred(nameof(ScrollToBottom));
			}
		}

		private void ScrollToBottom()
		{
			if (Scroll != null)
				Scroll.ScrollVertical = (int)Scroll.GetVScrollBar().MaxValue;
		}
	}
}
