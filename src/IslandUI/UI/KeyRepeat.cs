using System.Collections.Generic;
using UnityEngine;

namespace IslandUI.UI
{
    // A HELD KEY REPEATS, as in a text editor: once on the press, then after
    // Delay once every Interval while it stays down. For the keys our own
    // lists step through (the crafting search's suggestions, the console's
    // history), read through the same suppression bypass as FilterInput's own
    // key reads, since a focused field swallows Input for everyone else.
    //
    // Pressed answers once per key per frame and keeps that answer for the
    // frame, so two readers of one key in one frame agree.
    internal static class KeyRepeat
    {
        internal const float Delay = 0.4f;
        internal const float Interval = 0.05f;

        private sealed class State
        {
            public float NextAt;
            public int Frame = -1;
            public bool Answer;
        }

        private static readonly Dictionary<KeyCode, State> Keys = new Dictionary<KeyCode, State>();

        internal static bool Pressed(KeyCode key)
        {
            if (!Keys.TryGetValue(key, out State s))
            {
                s = new State();
                Keys.Add(key, s);
            }
            if (s.Frame == Time.frameCount)
            {
                return s.Answer;
            }
            s.Frame = Time.frameCount;
            s.Answer = Step(FilterInput.RawKeyDown(key), FilterInput.RawKey(key), Time.unscaledTime, ref s.NextAt);
            return s.Answer;
        }

        // The timing alone: true when this frame acts. A press acts and arms the
        // first repeat after Delay; a held key acts each time its next repeat is
        // due (once per frame at most, never catching up in a burst).
        internal static bool Step(bool down, bool held, float now, ref float nextAt)
        {
            if (down)
            {
                nextAt = now + Delay;
                return true;
            }
            if (!held || now < nextAt)
            {
                return false;
            }
            nextAt = Mathf.Max(nextAt + Interval, now);
            return true;
        }

        // For the harness, read-only: how many times a key held for `seconds`
        // acts, at a steady `fps`. Drives Step with a simulated timeline, since
        // the harness cannot hold a key.
        internal static int ActsWhileHeld(float seconds, float fps)
        {
            float nextAt = 0f;
            int acts = 0;
            int frames = Mathf.Max(1, Mathf.RoundToInt(seconds * fps));
            for (int f = 0; f < frames; f++)
            {
                if (Step(f == 0, true, f / fps, ref nextAt))
                {
                    acts++;
                }
            }
            return acts;
        }

        // For the harness, read-only: the acts of a tap, a hold just under the
        // delay, and a one-second hold, at 60 and at 30 fps.
        internal static string HeldActs()
        {
            return "tap=" + ActsWhileHeld(0.1f, 60f)
                + " underDelay=" + ActsWhileHeld(Delay - 0.05f, 60f)
                + " hold1s=" + ActsWhileHeld(1f, 60f)
                + " hold1s30fps=" + ActsWhileHeld(1f, 30f);
        }
    }
}
