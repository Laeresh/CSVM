using System.Collections.Generic;

namespace CSVM.Net;

/// <summary>The drop-oldest cap the net layer puts on arrivals it holds for a later reader, where
/// the newest is the one still worth having.</summary>
internal static class BoundedQueue
{
    /// <summary>Adds <paramref name="item"/>, first dropping the oldest when the queue already
    /// holds <paramref name="cap"/>. Answers whether one was dropped.</summary>
    public static bool EnqueueDroppingOldest<T>(this Queue<T> queue, T item, int cap)
    {
        bool full = queue.Count >= cap;
        if (full)
        {
            queue.Dequeue();
        }

        queue.Enqueue(item);
        return full;
    }
}
