using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Museum.Guide
{
    /// <summary>
    /// Messages sent one at a time, in order, by a background loop: <see cref="Enqueue"/> never waits, so a slow link
    /// never holds Unity's main thread (ClientWebSocket allows one send at a time).
    /// </summary>
    public class SendQueue : IDisposable
    {
        readonly Func<byte[], bool, Task> send;
        readonly ConcurrentQueue<(byte[] data, bool text)> queue = new ConcurrentQueue<(byte[], bool)>();
        readonly SemaphoreSlim signal = new SemaphoreSlim(0);
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        int pending;

        /// <param name="send">Sends one message (<c>text</c>: a text frame, else binary).</param>
        public SendQueue(Func<byte[], bool, Task> send)
        {
            this.send = send;
            Task.Run(Loop);
        }

        public void Enqueue(byte[] data, bool text)
        {
            Interlocked.Increment(ref pending);
            queue.Enqueue((data, text));
            signal.Release();
        }

        /// <summary>Tests: waits until everything queued was sent.</summary>
        public bool Drained(int timeoutMs) => SpinWait.SpinUntil(() => Volatile.Read(ref pending) == 0, timeoutMs);

        async Task Loop()
        {
            try
            {
                while (true)
                {
                    await signal.WaitAsync(stop.Token);
                    if (!queue.TryDequeue(out var m)) continue;
                    try { await send(m.data, m.text); }
                    catch (Exception) { /* a closed socket drops the message */ }
                    Interlocked.Decrement(ref pending);
                }
            }
            catch (OperationCanceledException) { }
        }

        public void Dispose() => stop.Cancel();
    }
}
