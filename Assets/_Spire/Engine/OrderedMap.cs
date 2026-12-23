using System;
using System.Collections.Generic;

namespace Spire.Engine
{
    /// <summary>
    /// Text keys to values, always walked in a known order: the order keys were added, until SortKeys puts them in ordinal order.
    /// The state sorts its maps at the start of every command, so a run continues the same way after a save, a load or a network copy.
    /// </summary>
    public class OrderedMap<T> : IOrderedMap
    {
        private readonly List<string> _keys = new List<string>();
        private readonly List<T> _values = new List<T>();

        Type IOrderedMap.ValueType => typeof(T);
        object IOrderedMap.ValueObject(int i) => _values[i];
        void IOrderedMap.PutObject(string key, object value) => this[key] = (T)value;

        public int Count => _keys.Count;
        public string KeyAt(int i) => _keys[i];
        public T ValueAt(int i) => _values[i];
        public string[] Keys => _keys.ToArray();
        public T[] Values => _values.ToArray();

        private int IndexOf(string key)
        {
            for (int i = 0; i < _keys.Count; i++) if (string.Equals(_keys[i], key, StringComparison.Ordinal)) return i;
            return -1;
        }

        public bool Has(string key) => key != null && IndexOf(key) >= 0;

        /// <summary>Reads default(T) for a missing key.</summary>
        public T this[string key]
        {
            get { int i = key == null ? -1 : IndexOf(key); return i < 0 ? default : _values[i]; }
            set { int i = IndexOf(key); if (i < 0) { _keys.Add(key); _values.Add(value); } else _values[i] = value; }
        }

        public void Remove(string key)
        {
            int i = IndexOf(key);
            if (i < 0) return;
            _keys.RemoveAt(i); _values.RemoveAt(i);
        }

        public void Clear() { _keys.Clear(); _values.Clear(); }

        public void SortKeys()
        {
            for (int i = 1; i < _keys.Count; i++)
            {
                var k = _keys[i]; var v = _values[i];
                int j = i - 1;
                while (j >= 0 && string.CompareOrdinal(_keys[j], k) > 0) { _keys[j + 1] = _keys[j]; _values[j + 1] = _values[j]; j--; }
                _keys[j + 1] = k; _values[j + 1] = v;
            }
        }
    }

    /// <summary>A map as the save and network format sees it, whatever it holds.</summary>
    internal interface IOrderedMap
    {
        int Count { get; }
        string KeyAt(int i);
        Type ValueType { get; }
        object ValueObject(int i);
        void PutObject(string key, object value);
    }

    /// <summary>Named whole numbers; a missing name reads as 0.</summary>
    public sealed class CounterMap : OrderedMap<int>
    {
        public CounterMap Copy()
        {
            var c = new CounterMap();
            for (int i = 0; i < Count; i++) c[KeyAt(i)] = ValueAt(i);
            return c;
        }

        /// <summary>Counts one down and forgets the name at 0.</summary>
        public void Tick(string key)
        {
            int n = this[key];
            if (n <= 0) return;
            if (n == 1) Remove(key); else this[key] = n - 1;
        }
    }
}
