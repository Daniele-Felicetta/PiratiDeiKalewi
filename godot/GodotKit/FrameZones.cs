using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace GodotKit
{
    /// <summary>
    /// Where a frame's time goes, by name: a zone opened around a piece of work (<c>using (FrameZones.Zone("name"))</c>)
    /// adds its time to that name. Off, and next to free, unless a probe turns it on; the probe reads the totals and
    /// clears them. Zones may nest: each counts its own whole time, the inner ones included.
    /// </summary>
    public static class FrameZones
    {
        /// <summary>Whether zones are timed at all.</summary>
        public static bool Enabled { get; set; }

        private static readonly Dictionary<string, (long ticks, long calls)> Totals = new();

        public readonly struct Scope : IDisposable
        {
            private readonly string _name;
            private readonly long _start;

            internal Scope(string name)
            {
                _name = name;
                _start = Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                if (_name == null) return;
                long spent = Stopwatch.GetTimestamp() - _start;
                Totals.TryGetValue(_name, out var t);
                Totals[_name] = (t.ticks + spent, t.calls + 1);
            }
        }

        /// <summary>Times what runs until the scope is disposed (nothing when zones are off).</summary>
        public static Scope Zone(string name) => Enabled ? new Scope(name) : default;

        /// <summary>Each zone's milliseconds and calls since the last <see cref="Clear"/>.</summary>
        public static IEnumerable<(string name, double ms, long calls)> Read()
        {
            foreach (var kv in Totals)
                yield return (kv.Key, kv.Value.ticks * 1000.0 / Stopwatch.Frequency, kv.Value.calls);
        }

        public static void Clear() => Totals.Clear();
    }
}
