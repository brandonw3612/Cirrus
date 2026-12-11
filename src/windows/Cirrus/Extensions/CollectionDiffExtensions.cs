using System.Collections.ObjectModel;
using DynamicData;

namespace Cirrus.Extensions;

/// <summary>
/// Incremental diff and synchronization extensions for observable UI collections.
/// </summary>
public static class CollectionDiffExtensions
{
    /// <summary>
    /// Gets the longest common subsequence between two collections.
    /// </summary>
    public static IReadOnlyCollection<T> LongestCommonSubsequenceWith<T>(this IReadOnlyList<T> a,
        IReadOnlyCollection<T> b, IEqualityComparer<T> equalityComparer)
    {
        var bList = b as IReadOnlyList<T> ?? b.ToList();
        var lengths = new int[a.Count + 1, bList.Count + 1];
        for (var i = 0; i < a.Count; i++)
        {
            for (var j = 0; j < bList.Count; j++)
            {
                if (equalityComparer.Equals(a[i], bList[j]))
                    lengths[i + 1, j + 1] = lengths[i, j] + 1;
                else
                    lengths[i + 1, j + 1] = Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var result = new List<T>();
        int x = a.Count, y = bList.Count;
        while (x is not 0 && y is not 0)
        {
            if (lengths[x, y] == lengths[x - 1, y]) x--;
            else if (lengths[x, y] == lengths[x, y - 1]) y--;
            else
            {
                result.Add(a[x - 1]);
                x--;
                y--;
            }
        }

        result.Reverse();
        return result;
    }

    /// <summary>
    /// Rearranges an <see cref="IExtendedList{T}"/> to match the order of <paramref name="targetCollection"/>
    /// using minimal move operations.
    /// </summary>
    public static void RearrangeWith<T>(this IExtendedList<T> collection,
        IReadOnlyCollection<T> targetCollection, IEqualityComparer<T> equalityComparer) =>
        RearrangeWithCore(collection, collection.Move, targetCollection, equalityComparer);

    /// <summary>
    /// Rearranges an <see cref="ObservableCollection{T}"/> to match the order of <paramref name="targetCollection"/>
    /// using minimal move operations.
    /// </summary>
    public static void RearrangeWith<T>(this ObservableCollection<T> collection,
        IReadOnlyCollection<T> targetCollection, IEqualityComparer<T> equalityComparer) =>
        RearrangeWithCore(collection, collection.Move, targetCollection, equalityComparer);

    /// <summary>
    /// Incrementally synchronizes an <see cref="IExtendedList{T}"/> to match <paramref name="target"/>
    /// via minimal removals, moves, and insertions.
    /// </summary>
    public static void SyncWith<T>(this IExtendedList<T> collection,
        IReadOnlyCollection<T> target, IEqualityComparer<T>? equalityComparer = null) =>
        SyncWithCore(collection, collection.Move, target, equalityComparer ?? EqualityComparer<T>.Default);

    /// <summary>
    /// Incrementally synchronizes an <see cref="ObservableCollection{T}"/> to match <paramref name="target"/>
    /// via minimal removals, moves, and insertions.
    /// </summary>
    public static void SyncWith<T>(this ObservableCollection<T> collection,
        IReadOnlyCollection<T> target, IEqualityComparer<T>? equalityComparer = null) =>
        SyncWithCore(collection, collection.Move, target, equalityComparer ?? EqualityComparer<T>.Default);

    private static void SyncWithCore<T>(
        IList<T> list,
        Action<int, int> moveAction,
        IReadOnlyCollection<T> target,
        IEqualityComparer<T> equalityComparer)
    {
        if (target.Count == 0)
        {
            list.Clear();
            return;
        }

        var itemsToRemove = list.Except(target, equalityComparer).ToList();
        foreach (var item in itemsToRemove)
        {
            list.Remove(item);
        }

        var intersection = target.Intersect(list, equalityComparer).ToList();
        RearrangeWithCore(list, moveAction, intersection, equalityComparer);

        var targetList = target as IReadOnlyList<T> ?? target.ToList();
        int m = 0, n = 0;
        while (m < targetList.Count)
        {
            if (n >= list.Count || !equalityComparer.Equals(list[n], targetList[m]))
                list.Insert(n, targetList[m]);
            m++;
            n++;
        }
    }

    private static void RearrangeWithCore<T>(
        IList<T> collection,
        Action<int, int> moveAction,
        IReadOnlyCollection<T> targetCollection,
        IEqualityComparer<T> equalityComparer)
    {
        var snapshot = collection as IReadOnlyList<T> ?? collection.ToList();
        var lcs = snapshot.LongestCommonSubsequenceWith(targetCollection, equalityComparer).ToList();
        int pl = -1;
        foreach (var target in targetCollection)
        {
            if (lcs.Contains(target, equalityComparer))
            {
                do
                {
                    pl++;
                } while (!equalityComparer.Equals(collection[pl], target));
            }
            else
            {
                var targetIndex = -1;
                for (var i = 0; i < collection.Count; i++)
                {
                    if (equalityComparer.Equals(collection[i], target))
                    {
                        targetIndex = i;
                        break;
                    }
                }

                if (targetIndex == -1) continue;
                if (targetIndex > pl) pl++;
                if (targetIndex != pl) moveAction(targetIndex, pl);
            }
        }
    }
}
