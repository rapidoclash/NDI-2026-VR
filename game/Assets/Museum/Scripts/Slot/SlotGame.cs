using System;
using System.Collections.Generic;
using Museum.Data;
using UnityEngine;

namespace Museum.Slot
{
    /// <summary>
    /// Pure game logic for the slot machine: spin, countdown, walk-away cancellation, and trip trigger.
    /// No Unity components, no input — driven by <see cref="SlotMachine"/>.
    /// </summary>
    public class SlotGame
    {
        public enum Phase { Idle, Spin, Countdown }

        /// <summary>Spin durations for the three reels (left to right), in seconds.</summary>
        public static readonly float[] SpinSeconds = { 1.4f, 1.9f, 2.4f };

        /// <summary>Countdown duration in seconds after the last reel stops.</summary>
        public const float CountdownSeconds = 3f;

        /// <summary>Horizontal distance from the start position that cancels the game.</summary>
        public const float WalkAway = 3f;

        /// <summary>Status text while idle.</summary>
        public const string Rest = "Tentez votre chance !";

        /// <summary>Status text while spinning.</summary>
        public const string Spinning = "Ça tourne…";

        readonly IReadOnlyList<Room> themed;
        readonly Func<string, bool> goTo;
        readonly System.Random random;

        Room drawnRoom;
        Phase currentPhase;
        float phaseTimer;
        Vector3 startHeadPos;
        bool goToCalled;

        /// <summary>Current phase of the game.</summary>
        public Phase Current => currentPhase;

        /// <summary>True while a game is in progress (Spin or Countdown).</summary>
        public bool Busy => currentPhase != Phase.Idle;

        /// <summary>The room the game will travel to (set when spin starts).</summary>
        public Room Room => drawnRoom;

        /// <summary>Current status text for the message line.</summary>
        public string Status { get; private set; }

        /// <summary>Raised when a spin starts with the drawn room.</summary>
        public event Action<Room> Started;

        /// <summary>
        /// Creates the game logic with the themed rooms, a trip function, and a random source.
        /// </summary>
        public SlotGame(IReadOnlyList<Room> themed, Func<string, bool> goTo, System.Random random)
        {
            this.themed = themed;
            this.goTo = goTo;
            this.random = random;
            currentPhase = Phase.Idle;
            Status = Rest;
        }

        /// <summary>
        /// Starts a new game. Returns false if already busy or if <paramref name="roomId"/> is not a themed room.
        /// <paramref name="roomId"/> null draws uniformly from the themed rooms.
        /// Records <paramref name="head"/> as the start position for walk-away detection.
        /// </summary>
        public bool Start(string roomId, Vector3 head)
        {
            if (Busy) return false;

            if (roomId != null)
            {
                drawnRoom = null;
                foreach (var r in themed)
                {
                    if (r.Id == roomId)
                    {
                        drawnRoom = r;
                        break;
                    }
                }
                if (drawnRoom == null) return false;
            }
            else
            {
                int idx = random.Next(themed.Count);
                drawnRoom = themed[idx];
            }

            startHeadPos = head;
            currentPhase = Phase.Spin;
            phaseTimer = 0f;
            goToCalled = false;
            Status = Spinning;
            if (Started != null) Started(drawnRoom);
            return true;
        }

        /// <summary>
        /// Advances the game by <paramref name="dt"/> seconds. <paramref name="head"/> is the current head position.
        /// Handles spin timing, countdown, walk-away cancellation, and the final trip.
        /// </summary>
        public void Tick(float dt, Vector3 head)
        {
            if (currentPhase == Phase.Idle) return;

            // Walk-away check (horizontal distance)
            float dx = head.x - startHeadPos.x;
            float dz = head.z - startHeadPos.z;
            float horizDist = Mathf.Sqrt(dx * dx + dz * dz);
            if (horizDist > WalkAway)
            {
                Cancel();
                return;
            }

            phaseTimer += dt;

            if (currentPhase == Phase.Spin)
            {
                if (phaseTimer < SpinSeconds[2]) return;
                currentPhase = Phase.Countdown;
                phaseTimer -= SpinSeconds[2];
            }
            if (currentPhase == Phase.Countdown)
            {
                float remaining = CountdownSeconds - phaseTimer;
                if (remaining > 0f)
                {
                    int n = Mathf.CeilToInt(remaining);
                    Status = $"{drawnRoom.Name} ! Départ dans {n}";
                }
                else
                {
                    if (!goToCalled)
                    {
                        goToCalled = true;
                        goTo(drawnRoom.EntryNode);
                    }
                    currentPhase = Phase.Idle;
                    Status = Rest;
                }
            }
        }

        /// <summary>
        /// Cancels the current game (if any), returning to idle with the rest message.
        /// </summary>
        public void Cancel()
        {
            currentPhase = Phase.Idle;
            phaseTimer = 0f;
            goToCalled = false;
            Status = Rest;
        }
    }
}
