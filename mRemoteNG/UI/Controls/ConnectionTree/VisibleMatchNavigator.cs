using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using mRemoteNG.Connection;

namespace mRemoteNG.UI.Controls.ConnectionTree
{
    /// <summary>
    /// Moves through the connections that a filtered connection tree is showing, for the Up, Down and Enter
    /// keys in the search box.
    /// </summary>
    /// <remarks>
    /// When the tree filters as the user types, no match is selected and the searcher that Up and Down use
    /// when it does not filter has no matches, so those keys had nothing to move through. These work on what
    /// the tree is showing instead. Folders are left out so that Enter, which opens a folder's connections
    /// all at once, never does that from the search box by accident.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    internal static class VisibleMatchNavigator
    {
        /// <summary>
        /// The connection after, or before, the current one. With no current connection among the visible
        /// ones, the first when going forward and the last when going back. Stops at either end.
        /// </summary>
        internal static ConnectionInfo? Step(IReadOnlyList<ConnectionInfo> visible, ConnectionInfo? current, bool forward)
        {
            if (visible.Count == 0)
                return null;

            int index = IndexOf(visible, current);
            if (index < 0)
                return forward ? visible[0] : visible[^1];

            return visible[Math.Clamp(index + (forward ? 1 : -1), 0, visible.Count - 1)];
        }

        /// <summary>
        /// The connection that Enter opens: the selected one if it is showing, otherwise the only one that
        /// is showing. Null when there is none to choose.
        /// </summary>
        internal static ConnectionInfo? ForEnter(IReadOnlyList<ConnectionInfo> visible, ConnectionInfo? selected)
        {
            if (IndexOf(visible, selected) >= 0)
                return selected;

            return visible.Count == 1 ? visible[0] : null;
        }

        private static int IndexOf(IReadOnlyList<ConnectionInfo> visible, ConnectionInfo? connection)
        {
            if (connection == null)
                return -1;

            for (int i = 0; i < visible.Count; i++)
            {
                if (ReferenceEquals(visible[i], connection))
                    return i;
            }

            return -1;
        }
    }
}