using System;
using System.Collections.Generic;
using System.Linq;

namespace Mercury.Editor.Utils.Extensions;

internal static class LinqExtensions {

    extension<T>(IEnumerable<T> source) {
        public IEnumerable<T> ForEachExt(Action<T> action) {
            IEnumerable<T> forEachExt = source as T[] ?? source.ToArray();
            foreach (T item in forEachExt) {
                action(item);
            }

            return forEachExt;
        }

        public int IndexOf(Func<T, bool> predicate) {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(predicate);

            int index = 0;
            foreach (T item in source) {
                if (predicate(item)) {
                    return index;
                }

                index++;
            }

            return -1; // Not found
        }
    }

    extension<TKey, TValue>(Dictionary<TKey, TValue> dict) where TKey : notnull {

        public void AddRange(IEnumerable<TKey> keys) {
            foreach (TKey key in keys) {
                dict.Add(key, default!);
            }
        }
    }
}