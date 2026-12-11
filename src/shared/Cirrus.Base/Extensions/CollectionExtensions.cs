using System.Collections.ObjectModel;

namespace Cirrus.Base.Extensions;

/// <summary>
/// Extensions for generic collections.
/// </summary>
public static class CollectionExtensions
{
    /// <summary>
    /// Get the index of the first element that matches the predicate.
    /// </summary>
    /// <typeparam name="T">Type of elements in the collection.</typeparam>
    /// <param name="collection">The collection.</param>
    /// <param name="predicate">Predicate to match the element.</param>
    /// <param name="startIndex">The index where we begin the search.</param>
    /// <returns>The index of the first element that matches the predicate. -1 if not found.</returns>
    public static int IndexOf<T>(this ObservableCollection<T> collection, Predicate<T> predicate, int startIndex = 0)
    {
        for (var i = startIndex; i < collection.Count; i++)
        {
            if (predicate(collection[i])) return i;
        }
        return -1;
    }

    public static IEnumerable<T> TakeAtMost<T>(this IEnumerable<T> source, int count)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0) yield break;
        using var enumerator = source.GetEnumerator();
        for (var i = 0; i < count && enumerator.MoveNext(); i++)
            yield return enumerator.Current;
    }

    public static async IAsyncEnumerable<T> TakeAtMostAsync<T>(this IAsyncEnumerable<T> source, int count)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0) yield break;
        var i = 0;
        await foreach (var item in source)
        {
            if (i >= count) yield break;
            yield return item;
            i++;
        }
    }

    public static bool IsEquivalentWith<T>(this IEnumerable<T> sequence, IEnumerable<T> another)
    {
        var a = sequence.ToHashSet();
        var b = another.ToHashSet();
        a.SymmetricExceptWith(b);
        return a.Count == 0;
    }

    public static ObservableCollection<T> ToObservableCollection<T>(this IEnumerable<T> source) => new(source);
    
    public static IEnumerable<T> Repeat<T>(this IEnumerable<T> source, int count)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0) yield break;
        var enumerable = source as T[] ?? [.. source];
        for (var i = 0; i < count; i++)
        {
            foreach (var item in enumerable)
            {
                yield return item;
            }
        }
    }
}