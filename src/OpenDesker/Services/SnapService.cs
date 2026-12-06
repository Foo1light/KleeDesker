using System;
using System.Collections.Generic;
using OpenDesker.Models;

namespace OpenDesker.Services;

/// <summary>
/// Provides fluid 1:1 dragging with gentle magnetic alignment to screen edges and sibling boxes.
/// </summary>
public static class SnapService
{
    public const double EdgeSnapThreshold = 9.0;

    public static (double Left, double Top) SnapMove(
        double rawLeft,
        double rawTop,
        double width,
        double height,
        IEnumerable<RectBox> workAreas,
        IEnumerable<RectBox> siblingBoxes,
        bool snapToGrid,
        double gridSize,
        bool snapToEdges)
    {
        // Keep free dragging 1:1 smooth without choppy grid quantization
        if (!snapToEdges && !snapToGrid) return (rawLeft, rawTop);
        if (!snapToEdges) return (rawLeft, rawTop);

        double bestDx = EdgeSnapThreshold + 1;
        double bestDy = EdgeSnapThreshold + 1;
        double snappedLeft = rawLeft;
        double snappedTop = rawTop;

        void ConsiderX(double candidateLeft)
        {
            double d = Math.Abs(rawLeft - candidateLeft);
            if (d < bestDx)
            {
                bestDx = d;
                snappedLeft = candidateLeft;
            }
        }

        void ConsiderY(double candidateTop)
        {
            double d = Math.Abs(rawTop - candidateTop);
            if (d < bestDy)
            {
                bestDy = d;
                snappedTop = candidateTop;
            }
        }

        foreach (var wa in workAreas)
        {
            ConsiderX(wa.Left + 16);
            ConsiderX(wa.Left);
            ConsiderX(wa.Right - width - 16);
            ConsiderX(wa.Right - width);

            ConsiderY(wa.Top + 16);
            ConsiderY(wa.Top);
            ConsiderY(wa.Bottom - height - 16);
            ConsiderY(wa.Bottom - height);
        }

        foreach (var sib in siblingBoxes)
        {
            ConsiderX(sib.Left);
            ConsiderX(sib.Right + 14);
            ConsiderX(sib.Right - width);
            ConsiderX(sib.Left - width - 14);

            ConsiderY(sib.Top);
            ConsiderY(sib.Bottom + 14);
            ConsiderY(sib.Bottom - height);
            ConsiderY(sib.Top - height - 14);
        }

        return (bestDx <= EdgeSnapThreshold ? snappedLeft : rawLeft,
                bestDy <= EdgeSnapThreshold ? snappedTop : rawTop);
    }

    public static RectBox ClampToBounds(double left, double top, double width, double height, RectBox bounds)
    {
        double w = Math.Max(180, Math.Min(width, bounds.Width));
        double h = Math.Max(80, Math.Min(height, bounds.Height));
        double l = Math.Max(bounds.Left - width + 60, Math.Min(left, bounds.Right - 60));
        double t = Math.Max(bounds.Top, Math.Min(top, bounds.Bottom - 40));
        return new RectBox(l, t, w, h);
    }
}
