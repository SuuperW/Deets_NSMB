using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Deets_NSMB
{
	public class TreeNode
	{
		public TreeViewNodeList Children { get; }

		private bool _expanded;
		public bool Expanded
		{
			get => _expanded;
			set
			{
				bool old = _expanded;
				_expanded = value;
				if (value != old)
					ExpandedChanged?.Invoke(this);
			}
		}

		public int NestingLevel { get; }

		/// <summary>
		/// This should only be null for the root node (which is invisible)
		/// </summary>
		public TreeNode? Parent { get; }

		public object? Tag { get; set; } // TODO: specialize?

		private string _text = "";
		public string Text
		{
			get => _text;
			set
			{
				if (_text != value)
				{
					_text = value;
					TextChanged?.Invoke(this);
				}
			}
		}

		internal event Action<TreeNode>? ExpandedChanged;
		internal event Action<TreeNode>? TextChanged;

		internal TreeNode(string text, TreeNode? parent, int? index = null)
		{
			Children = new() { Owner = this };
			Parent = parent;
			Text = text;

			NestingLevel = parent?.NestingLevel + 1 ?? 0;

			if (parent == null) return;
			if (index == null)
				parent.Children.Add(this);
			else
				parent.Children.Insert(index.Value, this);
		}

		public TreeNode? GetPreviousNode(bool ignoreChildren)
		{
			if (Parent == null) return null;

			int index = Parent.Children.IndexOf(this);
			if (index == 0) return Parent;
			if (index == -1) return null;
			else
			{
				TreeNode sibling = Parent.Children[index - 1];
				if (ignoreChildren || !sibling.Expanded) return sibling;
				if (sibling.Children.Count != 0) return sibling.Children[sibling.Children.Count - 1];
				return sibling;
			}
		}

		public TreeNode? GetNextNode(bool ignoreChildren)
		{
			if (!ignoreChildren && Children.Count != 0) return Children[0];
			if (Parent == null) return null;

			int index = Parent.Children.IndexOf(this);
			if (index == Parent.Children.Count - 1) return Parent.GetNextNode(true);
			if (index == -1) return null;
			else return Parent.Children[index + 1];
		}

		public int GetVisibleChildrenCount()
		{
			int count = 0;
			if (Expanded)
			{
				count += Children.Count;
				foreach (TreeNode node in Children)
					count += GetVisibleChildrenCount();
			}
			return count;
		}
	}

	public class TreeViewNodeList : ObservableCollection<TreeNode>
	{
		public required TreeNode Owner { get; init; }

		public TreeNode Add(string text)
		{
			TreeNode node = new(text, Owner);
			return node;
		}
	}
}
