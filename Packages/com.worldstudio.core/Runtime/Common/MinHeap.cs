using System;

namespace WorldStudio.Core
{
    /// <summary>Binary heap keyed by cost then insertion order, so equal-cost ties resolve identically everywhere.</summary>
    public sealed class MinHeap
    {
        private double[] _cost = new double[256];
        private int[] _item = new int[256];
        private int[] _order = new int[256];
        private int _next;
        public int Count { get; private set; }
        public void Clear() { Count = 0; _next = 0; }

        private bool Less(int a, int b) { return _cost[a] < _cost[b] || (_cost[a] == _cost[b] && _order[a] < _order[b]); }
        private void Swap(int a, int b)
        {
            double c = _cost[a]; _cost[a] = _cost[b]; _cost[b] = c;
            int t = _item[a]; _item[a] = _item[b]; _item[b] = t;
            t = _order[a]; _order[a] = _order[b]; _order[b] = t;
        }
        public void Push(int item, double cost)
        {
            if (Count == _cost.Length)
            {
                Array.Resize(ref _cost, Count * 2); Array.Resize(ref _item, Count * 2); Array.Resize(ref _order, Count * 2);
            }
            int i = Count++;
            _cost[i] = cost; _item[i] = item; _order[i] = _next++;
            while (i > 0) { int p = (i - 1) / 2; if (!Less(i, p)) break; Swap(i, p); i = p; }
        }
        public int Pop(out double cost)
        {
            int item = _item[0]; cost = _cost[0];
            Count--;
            if (Count > 0)
            {
                _cost[0] = _cost[Count]; _item[0] = _item[Count]; _order[0] = _order[Count];
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < Count && Less(l, m)) m = l;
                    if (r < Count && Less(r, m)) m = r;
                    if (m == i) break;
                    Swap(i, m); i = m;
                }
            }
            return item;
        }
    }
}
