using System.Collections.Generic;

namespace WorldStudio.Core
{
    /// <summary>One traversable step.</summary>
    public struct NavLink
    {
        public int To;
        public double Cost;
        /// <summary>walk | jump | double_jump | dash | dash_jump | drop | climb | swim</summary>
        public string Move;
        /// <summary>Item id needed (key), or null.</summary>
        public string Requires;
        public NavLink(int to, double cost, string move = "walk", string requires = null) { To = to; Cost = cost; Move = move; Requires = requires; }
    }

    /// <summary>
    /// Where a character of the map's player profile can stand and move. One implementation per map representation;
    /// validators, playtest bots and scoring only see this interface. Links may be one-way (drops).
    /// </summary>
    public interface INavGraph
    {
        /// <summary>Node ids are 0..Count-1.</summary>
        int Count { get; }
        /// <summary>Feet position.</summary>
        Vec3 Position(int node);
        /// <summary>Closest standable node, or -1 when nothing is within a few metres.</summary>
        int Nearest(Vec3 p);
        /// <summary>Clears and fills <paramref name="result"/>.</summary>
        void Links(int node, List<NavLink> result);
    }
}
