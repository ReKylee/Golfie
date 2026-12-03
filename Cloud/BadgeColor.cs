global using Color = Golfie.Economy.BadgeColor;
using System;

namespace Golfie.Economy;

// UnityEngine.Color's wire format for the .NET build.
[Serializable]
public struct BadgeColor(float r, float g, float b, float a = 1f)
{
    public float r = r, g = g, b = b, a = a;
}
