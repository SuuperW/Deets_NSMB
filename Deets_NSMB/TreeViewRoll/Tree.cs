using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using BizHawk.Client.EmuHawk;
using BizHawk.Client.EmuHawk.CustomControls;
using BizHawk.Common;
using BizHawk.Common.CollectionExtensions;

namespace Deets_NSMB
{
	// Row width depends on font size and padding
	// Column width is specified in column headers
	// Row width is specified for horizontal orientation
	public partial class Tree : Control
	{
		private List<TreeNode> _selectedItems = new();

		// scrollbar location(s) are calculated later (e.g. on resize)
		private readonly VScrollBar _vBar = new VScrollBar { Visible = false };
		private readonly HScrollBar _hBar = new HScrollBar { Visible = false };

		private readonly Timer _hoverTimer = new Timer();

		private SizeF _charSize;

		private int? _currentX;
		private int? _currentY;

		private int _drawHeight;
		private int _drawWidth;

		private TreeNode _root;

		private List<int> _nodeYs = new();
		private List<TreeNode> _nodesByY = new();

		public Tree()
		{
			SetStyle(ControlStyles.AllPaintingInWmPaint, true);
			SetStyle(ControlStyles.UserPaint, true);
			SetStyle(ControlStyles.SupportsTransparentBackColor, true);
			SetStyle(ControlStyles.Opaque, true);
			SetStyle(ControlStyles.OptimizedDoubleBuffer, true);

			// Deep in the bowels of winform documentation we discover these are necessary if you want your control to be able to have focus
			SetStyle(ControlStyles.Selectable, true);
			SetStyle(ControlStyles.UserMouse, true);

			// make the compiler happy; these are set in UpdateNodeSize
			_expandIcon = _collapseIcon = null!;
			UpdateNodeSize();

			Controls.Add(_vBar);
			Controls.Add(_hBar);

			_vBar.ValueChanged += VerticalBar_ValueChanged;
			_hBar.ValueChanged += HorizontalBar_ValueChanged;

			_hoverTimer.Interval = 750;
			_hoverTimer.Tick += HoverTimerEventProcessor;
			_hoverTimer.Stop();

			BackColor = Color.White;
			ForeColor = Color.Black;

			_root = new("", null);
			_root.Children.CollectionChanged += Node_CollectionChanged;

			CalculateYs();
		}

		/// <summary>
		/// Gets or sets the amount of empty space between nodes
		/// </summary>
		[DefaultValue(2)]
		[Category("Appearance")]
		public int NodeVerticalSeparation
		{
			get => _nodeVerticalSeparation;
			set
			{
				_nodeVerticalSeparation = value;
				CalculateYs();
			}
		}
		private int _nodeVerticalSeparation = 2;

		/// <summary>
		/// Gets or sets the scrolling speed
		/// Set 0 to use the default scroll speed
		/// </summary>
		[Category("Behavior")]
		public int ScrollSpeed
		{
			get
			{
				if (_scrollSpeed == -1) return VisibleRows - 1; // -1 to ensure we don't skip over a partially visible row
				else return _scrollSpeed;
			}
			set
			{
				if (value == 0) _scrollSpeed = SystemInformation.MouseWheelScrollLines;
				else _scrollSpeed = value;
			}
		}
		private int _scrollSpeed = SystemInformation.MouseWheelScrollLines;

		private void FastDraw()
		{
			if (_changeBegins > 0)
			{
				_drawRequired = true;
				return;
			}

			Invalidate(new Rectangle(Padding.Left, Padding.Top, _drawWidth, _drawHeight));
		}

		/// <summary>
		/// Gets or sets a value indicating whether multiple items can be selected
		/// </summary>
		[Category("Behavior")]
		[DefaultValue(true)]
		public bool MultiSelect { get; set; } = true;

		/// <summary>
		/// Gets or sets a value indicating whether pressing page up/down will cause
		/// the current selection to change
		/// </summary>
		[DefaultValue(true)]
		[Category("Behavior")]
		public bool ChangeSelectionWhenPaging { get; set; } = true;

		[DefaultValue(750)]
		[Category("Behavior")]
		public int HoverInterval
		{
			get => _hoverTimer.Interval;
			set => _hoverTimer.Interval = value;
		}

		/// <summary>
		/// Gets or sets the current node that the mouse is in.
		/// </summary>
		[Browsable(false)]
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public TreeNode? CurrentMouseNode
		{
			get => _currentMouseNode;
			set => _currentMouseNode = value;
		}
		TreeNode? _currentMouseNode = null;

		/// <summary>
		/// Gets the number of rows currently visible including partially visible rows.
		/// </summary>
		[Browsable(false)]
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public int VisibleRows
		{
			get
			{
				var result = _drawHeight / NodeHeight;
				return result < 0 ? 0 : result;
			}
		}

		[Browsable(false)]
		public bool AnyNodesSelected => _selectedItems.Count != 0;

		/// <summary>
		/// Returns one of the selected nodes, if any are selected.
		/// </summary>
		[Browsable(false)]
		public TreeNode? SelectedNode
		{
			get
			{
				if (_selectedItems.Count != 0) return _selectedItems[0];
				else return null;
			}
		}

		// A boolean that indicates if the TreeView is too large vertically and requires a vertical scrollbar.
		private bool NeedsVScrollbar { get; set; }

		// A boolean that indicates if the TreeView is too large horizontally and requires a horizontal scrollbar.
		private bool NeedsHScrollbar { get; set; }

		/// <summary>
		/// Fires when the mouse moves from one node to another
		/// </summary>
		[Category("Mouse")]
		public event NodeChangeEventHandler? PointedNodeChanged;
		public delegate void NodeChangeEventHandler(Tree sender, PointedNodeChangedEventArgs e);
		public class PointedNodeChangedEventArgs
		{
			public PointedNodeChangedEventArgs(TreeNode? oldNode, TreeNode? newNode)
			{
				OldNode = oldNode;
				NewNode = newNode;
			}

			public TreeNode? OldNode { get; }
			public TreeNode? NewNode { get; }
		}

		/// <summary>
		/// Fires when a node is hovered on
		/// </summary>
		[Category("Mouse")]
		public event HoverEventHandler? NodeHovered;
		public delegate void HoverEventHandler(Tree sender, NodeEventArgs e);
		public class NodeEventArgs
		{
			public NodeEventArgs(TreeNode node)
			{
				Node = node;
			}

			public TreeNode Node { get; }
		}

		/// <summary>
		/// Occurs whenever the 'SelectedItems' property for this control changes
		/// </summary>
		[Category("Behavior")]
		public event EventHandler? SelectedNodeChanged;

		[Category("Action")]
		[Description("Occurs when the verical scroll value changes")]
		public event ScrollEvent? VerticalScroll;
		public delegate void ScrollEvent(Tree sender, EventArgs e);

		[Category("Action")]
		[Description("Occurs when the horizontal scroll value changes")]
		public event ScrollEvent? HorizontalScroll;

		[Category("Action")]
		[Description("Occurs when a node's Expanded property changes")]
		public event NodeExpandEvent? NodeExpandedChanged;
		public delegate void NodeExpandEvent(Tree sender, NodeEventArgs e);

		public IEnumerable<TreeNode> AllNodes
		{
			get
			{
				if (_root.Children.Count == 0) yield break;
				List<int> indexes = new();
				List<TreeNode> nodes = new();
				TreeNode current = _root;
				do
				{
					if (current.Children.Count != 0)
					{
						indexes.Add(0);
						nodes.Add(current);
						current = current.Children[0];

						yield return current;
					}
					else
					{
						// next sibling
						int index = indexes[indexes.Count - 1];
						TreeNode node = nodes[nodes.Count - 1];
						index++;
						if (node.Children.Count >= index)
						{
							// it doesn't have one
							indexes.RemoveAt(indexes.Count - 1);
							nodes.RemoveAt(nodes.Count - 1);
						}
						else
						{
							current = node.Children[index];
							indexes[indexes.Count - 1] = index;

							yield return current;
						}
					}
				} while (indexes.Count != 0);
			}
		}

		public IEnumerable<TreeNode> RootNodes => _root.Children;

		// --- selection ---
		private TreeNode? _lastSelectedNode;

		public void SelectAll()
		{
			if (_root.Children.Count == 0) return;

			SelectAll(_root);
			_lastSelectedNode = _root.Children[0];

			SelectedNodeChanged?.Invoke(this, EventArgs.Empty);
			FastDraw();
		}

		private void SelectAll(TreeNode node)
		{
			foreach (TreeNode child in node.Children)
			{
				_selectedItems.Add(child);
				SelectAll(child);
			}
		}

		public void DeselectAll()
		{
			_selectedItems.Clear();
			if (_root.Children.Count != 0) _lastSelectedNode = _root.Children[0];

			SelectedNodeChanged?.Invoke(this, EventArgs.Empty);
			FastDraw();
		}

		public void SelectNode(TreeNode node, bool makeVisible)
		{
			_selectedItems.Add(node);
			_lastSelectedNode = node;

			BeginChange();
			if (makeVisible)
			{
				node.Parent!.Expanded = true;
				MakeNodeVisible(node);
			}
			SelectedNodeChanged?.Invoke(this, EventArgs.Empty);
			FastDraw();
			EndChange();
		}

		public void UnselectNode(TreeNode node, bool makeVisible)
		{
			_selectedItems.Remove(node);
			_lastSelectedNode = node;

			BeginChange();
			if (makeVisible) MakeNodeVisible(node);
			SelectedNodeChanged?.Invoke(this, EventArgs.Empty);
			FastDraw();
			EndChange();
		}

		public void SingleSelectNode(TreeNode node, bool makeVisible)
		{
			BeginChange();
			DeselectAll();
			SelectNode(node, makeVisible);
			EndChange();
		}

		// --- node visibility ---
		private bool IsFullyVisible(TreeNode node)
		{
			int index = _nodesByY.IndexOf(node);
			if (index == -1) return false;
			return _nodeYs[index] >= _vBar.Value + Padding.Top && _nodeYs[index] + NodeHeight < _hBar.Value + Height - Padding.Bottom;
		}

		public bool IsPartiallyVisible(TreeNode node)
		{
			int index = _nodesByY.IndexOf(node);
			if (index == -1) return false;
			return _nodeYs[index] + NodeHeight >= _vBar.Value + Padding.Top && _nodeYs[index] < _hBar.Value + Height - Padding.Bottom;
		}

		private bool IsAboveVisibleArea(TreeNode node)
		{
			int index = _nodesByY.IndexOf(node);
			if (index == -1) return false;
			return _nodeYs[index] + NodeHeight < _vBar.Value + Padding.Top;
		}

		/// <summary>
		/// Scrolls so that the given node is fully visible, if it isn't already.
		/// </summary>
		public void MakeNodeVisible(TreeNode? node)
		{
			if (node == null) return;

			int index = _nodesByY.IndexOf(node);
			if (index == -1) return;
			
			int maxScrollValue = _nodeYs[index] - Padding.Top;
			int minScrollValue = _nodeYs[index] + NodeHeight - _drawHeight;

			int value = Math.Min(maxScrollValue, Math.Max(minScrollValue, _vBar.Value));
			_vBar.Value = Math.Max(Math.Min(value, _vBar.Maximum - _vBar.LargeChange), 0);
		}

		// --- node modification ---
		public TreeNode AddNode(string text)
		{
			TreeNode node = new(text, _root);
			return node;
		}

		public TreeNode InsertNode(string text, TreeNode before)
		{
			TreeNode parentNode = before.Parent ?? throw new Exception("Inserting before roote?");
			int index = parentNode.Children.IndexOf(before);
			Debug.Assert(index != -1, "Node is not a child of its parent!");
			TreeNode node = new(text, parentNode, index);
			return node;
		}

		private void Node_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			CalculateYsAndWidth();

			if (e.NewItems == null)
			{
				BeginChange();
				if (e.Action == NotifyCollectionChangedAction.Remove)
				{
					foreach (TreeNode node in e.OldItems) _selectedItems.Remove(node);
				}
				else if (e.Action == NotifyCollectionChangedAction.Reset)
				{
					_selectedItems.Clear();
				}
				FastDraw();
				EndChange();
				return;
			}

			BeginChange();
			bool needDraw = false;
			foreach (var item in e.NewItems)
			{
				TreeNode node = (TreeNode)item;
				node.Children.CollectionChanged += Node_CollectionChanged;
				node.ExpandedChanged += Node_ExpandedChanged;
				node.TextChanged += Node_TextChanged;

				if (IsAboveVisibleArea(node))
					IncrementScrollBar(_vBar, true);
				else if (IsPartiallyVisible(node)) // This might actually be too slow to be worth checking.
					needDraw = true;
			}
			if (needDraw)
				FastDraw();
			EndChange();
		}

		private void Node_TextChanged(TreeNode node)
		{
			CalculateWidth();
			InvalidateNode(node);
		}

		private void Node_ExpandedChanged(TreeNode node)
		{
			BeginChange();

			CalculateYsAndWidth();
			if (IsAboveVisibleArea(node))
			{
				int scrollBy = NodeHeight * node.GetVisibleChildrenCount();
				_vBar.Value = Math.Min(_vBar.Value + scrollBy, _vBar.Maximum - _vBar.LargeChange);
			}
			FastDraw();

			NodeExpandedChanged?.Invoke(this, new(node));
			EndChange();
		}

		// ---
		private void HoverTimerEventProcessor(object sender, EventArgs e)
		{
			_hoverTimer.Stop();
			if (CurrentMouseNode != null)
				NodeHovered?.Invoke(this, new NodeEventArgs(CurrentMouseNode));
		}

		private void PointMouseToNewNode()
		{
			if (_currentX.HasValue && _currentY.HasValue)
			{
				TreeNode? newNode = CalculatePointedNode(_currentX.Value, _currentY.Value);
				NodeChanged(newNode);
			}
		}

		// --- event overrides ---
		protected override void OnMouseMove(MouseEventArgs e)
		{
			_currentX = e.X;
			_currentY = e.Y;

			TreeNode? newNode = CalculatePointedNode(e.X, e.Y);
			NodeChanged(newNode);

			base.OnMouseMove(e);
		}

		protected override void OnMouseLeave(EventArgs e)
		{
			_currentX = null;
			_currentY = null;

			NodeChanged(null);

			base.OnMouseLeave(e);
		}

		protected override void OnMouseDown(MouseEventArgs e)
		{
			if (CurrentMouseNode != null && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right))
			{
				int nodeX = CurrentMouseNode.NestingLevel * NodeIndentation;
				int endBoxX = nodeX + _boxWidth;
				int mouseX = _currentX ?? -1;

				if (mouseX >= endBoxX)
				{
					if (ModifierKeys is Keys.Shift)
					{
						if (_selectedItems.Count != 0 && _lastSelectedNode != null)
						{
							if (!_selectedItems.Contains(CurrentMouseNode))
							{
								int indexStart = _nodesByY.IndexOf(_lastSelectedNode);
								int indexEnd = _nodesByY.IndexOf(CurrentMouseNode);
								if (indexStart == -1 || indexEnd == -1)
									SelectNode(CurrentMouseNode, false);
								else
								{
									if (indexStart > indexEnd)
									{
										int temp = indexEnd;
										indexEnd = indexStart;
										indexStart = indexEnd;
									}
									for (int i = indexStart; i <= indexEnd; i++)
										SelectNode(_nodesByY[i], false);
								}
							}
							_lastSelectedNode = CurrentMouseNode;
						}
						else
						{
							SelectNode(CurrentMouseNode, false);
						}
					}
					else if (ModifierKeys is Keys.Control)
					{
						if (_selectedItems.Contains(CurrentMouseNode))
							UnselectNode(CurrentMouseNode, false);
						else
							SelectNode(CurrentMouseNode, false);
					}
					else if (ModifierKeys != Keys.Alt)
					{
						SingleSelectNode(CurrentMouseNode, false);
					}
				}
				else if (mouseX >= nodeX && CurrentMouseNode.Children.Count != 0)
				{
					CurrentMouseNode.Expanded = !CurrentMouseNode.Expanded;
				}
			}

			base.OnMouseDown(e);
		}

		protected override void OnMouseWheel(MouseEventArgs e)
		{
			IncrementScrollBar(_vBar, e.Delta < 0);
		}

		// This allows arrow keys to be detected by KeyDown.
		protected override void OnPreviewKeyDown(PreviewKeyDownEventArgs e)
		{
			if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
			{
				e.IsInputKey = true;
			}
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			if (e.IsPressed(Keys.Escape))
			{
				DeselectAll();
				FastDraw();
			}
			// Scroll
			else if (e.IsPressed(Keys.PageUp))
			{
				if (ChangeSelectionWhenPaging)
					ChangeSelectionUp(VisibleRows);
				else
					_vBar.Value -= NodeHeight * VisibleRows;
			}
			else if (e.IsPressed(Keys.PageDown))
			{
				if (ChangeSelectionWhenPaging)
					ChangeSelectionDown(VisibleRows);
				else
					_vBar.Value += NodeHeight * VisibleRows;
			}
			else if (e.IsPressed(Keys.Home))
			{
				BeginChange();
				DeselectAll();
				ChangeSelectionUp(1);
				EndChange();
			}
			else if (e.IsPressed(Keys.End))
			{
				BeginChange();
				DeselectAll();
				ChangeSelectionDown(1);
				EndChange();
			}
			else if (e.IsPressed(Keys.Up))
			{
				ChangeSelectionUp(1);
			}
			else if (e.IsPressed(Keys.Down))
			{
				ChangeSelectionDown(1);
			}
			else if (e.IsShift(Keys.Up))
			{
				if (MultiSelect && _lastSelectedNode != null)
				{
					TreeNode? target = GetPreviousNode(1, _lastSelectedNode);
					if (target != null)
					{
						if (_selectedItems.Contains(_lastSelectedNode) && _selectedItems.Contains(target))
							UnselectNode(_lastSelectedNode, true);
						else
							SelectNode(target, true);
					}
				}
				else
					ChangeSelectionUp(1);
			}
			else if (e.IsShift(Keys.Down))
			{
				if (MultiSelect && _lastSelectedNode != null)
				{
					TreeNode? target = GetNextNode(1, _lastSelectedNode);
					if (target != null)
					{
						if (_selectedItems.Contains(_lastSelectedNode) && _selectedItems.Contains(target))
							UnselectNode(_lastSelectedNode, true);
						else
							SelectNode(target, true);
					}
				}
				else
					ChangeSelectionDown(1);
			}
			else if (e.IsPressed(Keys.Left))
			{
				if (AnyNodesSelected)
				{
					TreeNode selected = _selectedItems[0];
					if (selected.Parent != _root)
						SingleSelectNode(selected.Parent!, true);
				}
			}
			else if (e.IsPressed(Keys.Right))
			{
				if (AnyNodesSelected)
				{
					TreeNode selected = _selectedItems[0];
					if (selected.Children.Count != 0)
						SingleSelectNode(selected.Children[0], true);
				}
			}

			base.OnKeyDown(e);
		}

		protected override void OnResize(EventArgs e)
		{
			RecalculateScrollBars();
			RepositionScrollbars();
			base.OnResize(e);
			FastDraw();
		}

		protected override void OnFontChanged(EventArgs e)
		{
			UpdateNodeSize();

			base.OnFontChanged(e);
		}

		// ---
		private void IncrementScrollBar(ScrollBar bar, bool increment)
		{
			int newVal;
			if (increment)
			{
				newVal = bar.Value + bar.SmallChange * ScrollSpeed;
				if (newVal > bar.Maximum - bar.LargeChange)
				{
					newVal = bar.Maximum - bar.LargeChange;
				}
			}
			else
			{
				newVal = bar.Value - bar.SmallChange * ScrollSpeed;
				if (newVal < 0)
				{
					newVal = 0;
				}
			}

			bar.Value = newVal;

			BeginChange();
			FastDraw();
			PointMouseToNewNode();
			EndChange();
		}

		private TreeNode? GetPreviousNode(int count, TreeNode? node = null)
		{
			if (node == null && _selectedItems.Count == 0)
			{
				if (_root.Children.Count == 0) return null;
				else return _root.Children[0];
			}

			node ??= _selectedItems[0];
			TreeNode? target = node.GetPreviousNode(false);
			for (int i = 1; i < count; i++) target = target?.GetPreviousNode(false);
			return target;
		}
		private TreeNode? GetNextNode(int count, TreeNode? node = null)
		{
			if (node == null && _selectedItems.Count == 0)
			{
				if (_root.Children.Count == 0) return null;
				TreeNode result = _root.Children[_root.Children.Count - 1];
				while (result.Children.Count != 0)
					result = result.Children[result.Children.Count - 1];
				return result;
			}

			node ??= _selectedItems[0];
			TreeNode? target = node.GetNextNode(!node.Expanded);
			for (int i = 1; i < count; i++) target = target?.GetNextNode(!target.Expanded);
			return target;
		}

		private void ChangeSelectionUp(int count)
		{
			TreeNode? target = GetPreviousNode(count);
			if (target == null || target == _root) return;

			SingleSelectNode(target, true);
		}
		private void ChangeSelectionDown(int count)
		{
			TreeNode? target = GetNextNode(count);
			if (target == null) return;

			SingleSelectNode(target, true);
		}

		/// <summary>
		/// Call this function to change the CurrentNode to newNode
		/// </summary>
		/// <returns>true if CurrentNode was changed</returns>
		private bool NodeChanged(TreeNode? newNode)
		{
			if (newNode == CurrentMouseNode) return false;

			TreeNode? lastMouseNode = CurrentMouseNode;
			CurrentMouseNode = newNode;

			PointedNodeChanged?.Invoke(this, new PointedNodeChangedEventArgs(lastMouseNode, CurrentMouseNode));

			if (newNode != null)
				_hoverTimer.Start();
			else
				_hoverTimer.Stop();

			InvalidateNode(lastMouseNode);
			InvalidateNode(newNode);
			return true;
		}

		private void VerticalBar_ValueChanged(object sender, EventArgs e)
		{
			BeginChange();

			FastDraw();
			PointMouseToNewNode();
			VerticalScroll?.Invoke(this, e);

			EndChange();
		}

		private void HorizontalBar_ValueChanged(object sender, EventArgs e)
		{
			BeginChange();

			FastDraw();
			PointMouseToNewNode();
			HorizontalScroll?.Invoke(this, e);

			EndChange();
		}

		private bool _recalcScrollNeeded = false;
		// ScrollBar.Maximum = DesiredValue + ScrollBar.LargeChange - 1
		// See MSDN Page for more information on the dumb ScrollBar.Maximum Property
		private void RecalculateScrollBars()
		{
			if (_changeBegins != 0)
			{
				_recalcScrollNeeded = true;
				return;
			}
			_recalcScrollNeeded = false;

			NeedsVScrollbar = _nodeYs[_nodeYs.Count - 1] > Height - Padding.Vertical;
			NeedsHScrollbar = _maxWidth > Width - Padding.Horizontal;
			_drawWidth = (NeedsVScrollbar ? Width - _vBar.Width : Width) - Padding.Horizontal;
			_drawHeight = (NeedsHScrollbar ? Height - _hBar.Height : Height) - Padding.Vertical;
			// need V might have become true due to need H changing, and vice versa
			NeedsVScrollbar = _nodeYs[_nodeYs.Count - 1] > _drawHeight;
			NeedsHScrollbar = _maxWidth > _drawWidth;
			_drawWidth = (NeedsVScrollbar ? Width - _vBar.Width : Width) - Padding.Horizontal;
			_drawHeight = (NeedsHScrollbar ? Height - _hBar.Height : Height) - Padding.Vertical;

			if (VisibleRows > 0)
			{
				_vBar.Maximum = Math.Max((VisibleRows - 1) * NodeHeight, _vBar.Maximum); // ScrollBar.Maximum is dumb
				_vBar.LargeChange = (VisibleRows - 1) * NodeHeight;
				// DrawWidth can be negative if the control is small enough
				// Clamp LargeChange to 0 here to prevent exceptions
				_hBar.LargeChange = Math.Max(0, _drawWidth / 2);
			}

			// Update VBar
			if (NeedsVScrollbar)
			{
				_vBar.Maximum = _nodeYs[_nodeYs.Count - 1] + _drawHeight - NodeHeight - Padding.Bottom;
				if (_vBar.Maximum < 0)
				{
					_vBar.Maximum = 0;
				}

				_vBar.SmallChange = NodeHeight;
				_vBar.Height = Height;
				_vBar.Visible = true;
			}
			else
			{
				_vBar.Visible = false;
				_vBar.Value = 0;
			}

			// Update HBar
			if (NeedsHScrollbar)
			{
				_hBar.Maximum = _maxWidth + Padding.Horizontal;

				_hBar.Width = Width - (NeedsVScrollbar ? (_vBar.Width + 1) : 0);
				_hBar.Visible = true;
			}
			else
			{
				_hBar.Visible = false;
				_hBar.Value = 0;
			}
		}

		public void RepositionScrollbars()
		{
			int edge = Parent != null ? Math.Min(Width, Parent.Width - Left) : Width;
			_vBar.Location = new Point(Math.Max(edge - _vBar.Width, 0), 0);

			edge = Parent != null ? Math.Min(Height, Parent.Height - Top) : Height;
			_hBar.Location = new Point(0, Math.Max(edge - _hBar.Height, 0));
		}

		/// <summary>
		/// Finds the specific node that contains the (x, y) coordinate.
		/// </summary>
		private TreeNode? CalculatePointedNode(int x, int y)
		{
			// translate from control-relative to root-relative
			y += _vBar.Value;

			if (y < Padding.Top) return null;

			int index = _nodeYs.BinarySearch(y);
			if (index < 0) index = ~index - 1;
			if (index >= _nodesByY.Count || index < 0) return null;
			
			TreeNode node = _nodesByY[index];
			int nodeX = NodeIndentation * node.NestingLevel;
			if (x > nodeX) return node;
			else return null;
		}

		/// <summary>
		/// Converts a row number to a vertical coordinate.
		/// </summary>
		/// <returns>A vertical coordinate.</returns>
		private int RowsToPixels(int index)
		{
			return index * NodeHeight;
		}

		/// <summary>
		/// Converts a vertical coordinate to a row number.
		/// </summary>
		/// <returns>A row number between 0 and VisibleRows.</returns>
		private int PixelsToRows(int pixels)
		{
			// Using Math.Floor and float because integer division rounds towards 0 but we want to round down.
			return (int)Math.Floor((float)pixels / NodeHeight);
		}

		// The height of a node.
		private int NodeHeight => (int)_charSize.Height + NodeVerticalSeparation;

		private int NodeIndentation { get; set; } = 10;

		public int TextHeight => (int)_charSize.Height;

		private int _boxWidth;

		/// <summary>
		/// Call when font is changed.
		/// </summary>
		private void UpdateNodeSize()
		{
			using Graphics g = CreateGraphics();

			// Measure width change to ignore extra padding at start/end
			Size size1 = TextRenderer.MeasureText(g, "A", Font);
			Size size2 = TextRenderer.MeasureText(g, "AA", Font);
			_charSize = new SizeF(size2.Width - size1.Width, size1.Height);
		
			int iconSize = (int)(_charSize.Height / 1.7f);
			int lineWidth = (int)(_charSize.Height / 12);
			if (lineWidth == 0) lineWidth = 1;
			if (iconSize % 2 != lineWidth % 2) iconSize--;
			_expandIcon = new(iconSize, iconSize);
			_collapseIcon = new(iconSize, iconSize);
			_boxWidth = (int)(iconSize * 1.28);

			using Graphics ge = Graphics.FromImage(_expandIcon);
			using Graphics gc = Graphics.FromImage(_collapseIcon);

			Pen pen = new Pen(ForeColor, lineWidth);
			// minus 1: GDI+ draws rectangles too big
			ge.DrawRectangle(pen, 0, 0, iconSize-1, iconSize-1);
			gc.DrawRectangle(pen, 0, 0, iconSize-1, iconSize-1);

			ge.DrawLine(pen, new PointF(lineWidth * 2, iconSize / 2), new PointF(iconSize-1 - lineWidth * 2, iconSize / 2));
			gc.DrawLine(pen, new PointF(lineWidth * 2, iconSize / 2), new PointF(iconSize-1 - lineWidth * 2, iconSize / 2));

			ge.DrawLine(pen, new PointF(iconSize / 2, lineWidth * 2), new PointF(iconSize / 2, iconSize-1 - lineWidth * 2));
		}

		public Point? LocationOfNodeAt(int y)
		{
			if (y == -1)
			{
				if (_currentY.HasValue)
					y = _currentY.Value;
				else
					return null;
			}

			y += _vBar.Value;
			if (_nodeYs[_nodeYs.Count - 1] + NodeHeight <= y)
				return null;
			
			int index = _nodeYs.BinarySearch(y);
			if (index < 0) index = ~index - 1;
			if (index < 0) index = 0;
			TreeNode node = _nodesByY[index];
			int x = node.NestingLevel * NodeIndentation + _boxWidth + Padding.Left - _hBar.Value;

			int extraY = (y - Padding.Top) % NodeHeight;
			return new(x - _hBar.Value, y - extraY - _vBar.Value);
		}

		// --- drawing ---

		private int _currentNodeY = 0;
		private int _maxWidth = 0;

		private Bitmap _expandIcon;
		private Bitmap _collapseIcon;

		private void CalculateYsAndWidth()
		{
			CalculateYs(false);
			CalculateWidth(true);
		}

		private void CalculateYs(bool recalcScroll = true)
		{
			_nodeYs.Clear();
			_nodesByY.Clear();

			_currentNodeY = Padding.Top;
			int x = Padding.Left;
			foreach (TreeNode node in _root.Children)
				CalculateYs(node);

			_nodeYs.Add(_currentNodeY);

			if (recalcScroll) RecalculateScrollBars();
		}

		private void CalculateYs(TreeNode node)
		{
			_nodeYs.Add(_currentNodeY);
			_nodesByY.Add(node);

			_currentNodeY += NodeHeight;
			if (node.Expanded)
			{
				foreach (TreeNode child in node.Children)
					CalculateYs(child);
			}
		}

		private void CalculateWidth(bool recalcScroll = true)
		{
			int index = _nodeYs.BinarySearch(_vBar.Value);
			if (index < 0) index = ~index - 1;
			if (index < 0) index = 0;

			int maxWidth = 0;
			using Graphics g = CreateGraphics();
			while (index < _nodesByY.Count && _nodeYs[index] < _drawHeight + Padding.Top + _vBar.Value)
			{
				TreeNode node = _nodesByY[index];
				int x = node.NestingLevel * NodeIndentation + _boxWidth;
				int w = TextRenderer.MeasureText(g, node.Text, Font).Width;
				maxWidth = Math.Max(x + w, maxWidth);

				index++;
			}

			_maxWidth = maxWidth;

			if (recalcScroll) RecalculateScrollBars();
		}

		protected override void OnVisibleChanged(EventArgs e)
		{
			base.OnVisibleChanged(e);
			if (Visible) FastDraw();
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			_drawRequired = false;
			_invalidations.Clear();

			if (!Visible) return; // Why does it even let us draw when invisible?

			e.Graphics.Clear(BackColor);

			int index = _nodeYs.BinarySearch(_vBar.Value + e.ClipRectangle.Top);
			if (index < 0) index = ~index - 1;
			if (index < 0) index = 0;

			int drawBottom = e.ClipRectangle.Bottom + _vBar.Value;
			while (index < _nodesByY.Count && _nodeYs[index] < drawBottom)
			{
				DrawNode(_nodesByY[index], e.Graphics, _nodeYs[index] - _vBar.Value);
				index++;
			}
		}

		private List<Rectangle> _invalidations = new();
		private bool _invalidatingByEndChange = false;
		protected override void OnInvalidated(InvalidateEventArgs e)
		{
			// A call to BeginChange right after an invalidation can cancel an invalidation, but WE DON'T WANT TO EVER CANCEL.
			if (!_invalidatingByEndChange) _invalidations.Add(e.InvalidRect);
			// How incredibly stupid that we need this check.
			if (Visible)
				base.OnInvalidated(e);
		}

		private static Brush _highlightBrush = new SolidBrush(SystemColors.MenuHighlight);
		private static Brush _hoverBrush = new SolidBrush(Color.LightGray);
		private void DrawNode(TreeNode node, Graphics g, int y)
		{
			int x = node.NestingLevel * NodeIndentation + Padding.Left - _hBar.Value;

			// background
			if (_selectedItems.Contains(node))
				g.FillRectangle(_highlightBrush, Padding.Right, y, _drawWidth - Padding.Horizontal, TextHeight);
			else if (node == CurrentMouseNode)
				g.FillRectangle(_hoverBrush, Padding.Right, y, _drawWidth - Padding.Horizontal, TextHeight);
			
			// box
			if (node.Children.Count != 0)
			{
				if (node.Expanded) g.DrawImage(_collapseIcon, new Point(x, y + (int)(_boxWidth * 0.55)));
				else g.DrawImage(_expandIcon, new Point(x, y + (int)(_boxWidth * 0.55)));
			}
			x += _boxWidth;

			// text
			Rectangle rect = new(x, y, _drawWidth - x, TextHeight);
			TextRenderer.DrawText(g, node.Text, Font, rect, ForeColor, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			// Do nothing, and this should never be called
		}

		private void InvalidateNode(TreeNode? node)
		{
			if (node == null) return;
			int index = _nodesByY.IndexOf(node);
			if (index == -1) return;

			int top = _nodeYs[index] - _vBar.Value;
			int bot = top + NodeHeight;
			if (top > _drawHeight + Padding.Top) return;
			if (bot < 0) return;

			Invalidate(new Rectangle(0, top, Width, NodeHeight));
		}

		private int _changeBegins = 0;
		private bool _drawRequired = false;
		public void BeginChange()
		{
			if (_changeBegins == 0)
			{
				this.SuspendDrawing();
			}
			_changeBegins++;
		}
		public void EndChange()
		{
			_changeBegins--;
			if (_changeBegins < 0) _changeBegins = 0;
			if (_changeBegins == 0)
			{
				this.ResumeDrawing();
				if (_recalcScrollNeeded) RecalculateScrollBars();
				if (!Visible) return;
				// We don't clear any state here: a later call to BeginChange -> SuspendDrawing can still happen before OnPaint, and that would cancel the invalidations ... so we'll need to do them again
				if (_drawRequired) FastDraw();
				else
				{
					_invalidatingByEndChange = true;
					foreach (Rectangle r in _invalidations)
						Invalidate(r);
					_invalidatingByEndChange = false;
				}
			}
		}
	}
}
