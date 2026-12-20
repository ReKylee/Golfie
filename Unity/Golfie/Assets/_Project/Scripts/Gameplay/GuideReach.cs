using System;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// How far the aim guide follows the shot and what it follows it through. Club upgrades extend it.
    /// </summary>
    [Serializable]
    public struct GuideReach
    {
        [Tooltip("Longest the aim guide gets along its path, bounces included, in metres. The jump between two portals counts for nothing. A weaker shot shows a shorter guide that ends where the ball stops.")]
        [Min(0f)] public float Length;

        [Tooltip("Walls the aim guide bounces off before it stops at the next one.")]
        [Min(0)] public int Bounces;

        [Tooltip("Bends the aim guide with the wind inside Wind Fields. Off, the guide shows the path the ball would take with no wind.")]
        public bool WindFields;

        [Tooltip("Carries the aim guide on from the partner portal. Off, the guide stops at the first portal that is on.")]
        public bool Portals;
    }
}
