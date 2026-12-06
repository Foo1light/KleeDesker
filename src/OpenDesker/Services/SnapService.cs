using System;
using System.Collections.Generic;
using OpenDesker.Models;

namespace OpenDesker.Services;

public enum GuideOrientation
{
    Vertical,
    Horizontal
}

public sealed record AlignmentGuide(
    GuideOrientation Orientation,
    double Position,
    double Start,
    double End,
    string? BadgeText = null);

public sealed record SizeBadge(
    RectBox Box,
    string Text);

public sealed record SnapResult(
    double Left,
    double Top,
    double Width,
    double Height,
    List<AlignmentGuide> Guides,
    List<SizeBadge> SizeBadges);

/// <summary>
/// Provides fluid 1:1 dragging/resizing with magnetic alignment, equal-size snapping,
/// and visual guide line geometry for desktop boxes.
/// </summary>
public static class SnapService
{
    public const double EdgeSnapThreshold = 9.0;
    public const double PreferredBoxGap = 14.0;
    public const double ScreenMargin = 16.0;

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
        var res = SnapMoveWithGuides(rawLeft, rawTop, width, height, workAreas, siblingBoxes, snapToEdges);
        return (res.Left, res.Top);
    }

    public static SnapResult SnapMoveWithGuides(
        double rawLeft,
        double rawTop,
        double width,
        double height,
        IEnumerable<RectBox> workAreas,
        IEnumerable<RectBox> siblingBoxes,
        bool snapToEdges)
    {
        var guides = new List<AlignmentGuide>();
        var badges = new List<SizeBadge>();

        if (!snapToEdges)
            return new SnapResult(rawLeft, rawTop, width, height, guides, badges);

        var siblings = siblingBoxes as IReadOnlyList<RectBox> ?? new List<RectBox>(siblingBoxes);
        var areas = workAreas as IReadOnlyList<RectBox> ?? new List<RectBox>(workAreas);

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

        foreach (var wa in areas)
        {
            ConsiderX(wa.Left + ScreenMargin);
            ConsiderX(wa.Right - width - ScreenMargin);
            ConsiderX(wa.Left + (wa.Width - width) / 2.0);

            ConsiderY(wa.Top + ScreenMargin);
            ConsiderY(wa.Bottom - height - ScreenMargin);
            ConsiderY(wa.Top + (wa.Height - height) / 2.0);
        }

        foreach (var sib in siblings)
        {
            // Flush & gap alignment
            ConsiderX(sib.Left);
            ConsiderX(sib.Right - width);
            ConsiderX(sib.Left + (sib.Width - width) / 2.0);
            ConsiderX(sib.Right + PreferredBoxGap);
            ConsiderX(sib.Left - width - PreferredBoxGap);

            ConsiderY(sib.Top);
            ConsiderY(sib.Bottom - height);
            ConsiderY(sib.Top + (sib.Height - height) / 2.0);
            ConsiderY(sib.Bottom + PreferredBoxGap);
            ConsiderY(sib.Top - height - PreferredBoxGap);
        }

        double finalLeft = bestDx <= EdgeSnapThreshold ? snappedLeft : rawLeft;
        double finalTop = bestDy <= EdgeSnapThreshold ? snappedTop : rawTop;
        double finalRight = finalLeft + width;
        double finalBottom = finalTop + height;
        double finalCenterX = finalLeft + width / 2.0;
        double finalCenterY = finalTop + height / 2.0;

        const double tol = 0.6;

        foreach (var sib in siblings)
        {
            double minY = Math.Min(finalTop, sib.Top) - 10;
            double maxY = Math.Max(finalBottom, sib.Bottom) + 10;
            double minX = Math.Min(finalLeft, sib.Left) - 10;
            double maxX = Math.Max(finalRight, sib.Right) + 10;
            double sibCenterX = sib.Left + sib.Width / 2.0;
            double sibCenterY = sib.Top + sib.Height / 2.0;

            if (Math.Abs(finalLeft - sib.Left) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, sib.Left, minY, maxY));
            if (Math.Abs(finalRight - sib.Right) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, sib.Right, minY, maxY));
            if (Math.Abs(finalCenterX - sibCenterX) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, sibCenterX, minY, maxY));
            if (Math.Abs(finalLeft - (sib.Right + PreferredBoxGap)) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, Math.Max(finalTop, sib.Top) + Math.Min(height, sib.Height) / 2.0, sib.Right, finalLeft, $"{(int)PreferredBoxGap} px"));
            if (Math.Abs((finalRight + PreferredBoxGap) - sib.Left) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, Math.Max(finalTop, sib.Top) + Math.Min(height, sib.Height) / 2.0, finalRight, sib.Left, $"{(int)PreferredBoxGap} px"));

            if (Math.Abs(finalTop - sib.Top) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, sib.Top, minX, maxX));
            if (Math.Abs(finalBottom - sib.Bottom) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, sib.Bottom, minX, maxX));
            if (Math.Abs(finalCenterY - sibCenterY) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, sibCenterY, minX, maxX));
            if (Math.Abs(finalTop - (sib.Bottom + PreferredBoxGap)) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, Math.Max(finalLeft, sib.Left) + Math.Min(width, sib.Width) / 2.0, sib.Bottom, finalTop, $"{(int)PreferredBoxGap} px"));
            if (Math.Abs((finalBottom + PreferredBoxGap) - sib.Top) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, Math.Max(finalLeft, sib.Left) + Math.Min(width, sib.Width) / 2.0, finalBottom, sib.Top, $"{(int)PreferredBoxGap} px"));
        }

        foreach (var wa in areas)
        {
            double waCenterX = wa.Left + wa.Width / 2.0;
            double waCenterY = wa.Top + wa.Height / 2.0;
            if (Math.Abs(finalCenterX - waCenterX) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, waCenterX, wa.Top + 16, wa.Bottom - 16));
            if (Math.Abs(finalCenterY - waCenterY) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, waCenterY, wa.Left + 16, wa.Right - 16));
        }

        return new SnapResult(finalLeft, finalTop, width, height, guides, badges);
    }

    public static SnapResult SnapResizeWithGuides(
        double rawLeft,
        double rawTop,
        double rawWidth,
        double rawHeight,
        bool resizeLeft,
        bool resizeRight,
        bool resizeTop,
        bool resizeBottom,
        double minWidth,
        double minHeight,
        IEnumerable<RectBox> siblingBoxes,
        bool snapToEdges)
    {
        double w = Math.Max(minWidth, rawWidth);
        double h = Math.Max(minHeight, rawHeight);
        double l = rawLeft;
        double t = rawTop;

        var guides = new List<AlignmentGuide>();
        var badges = new List<SizeBadge>();
        if (!snapToEdges)
            return new SnapResult(l, t, w, h, guides, badges);

        var siblings = siblingBoxes as IReadOnlyList<RectBox> ?? new List<RectBox>(siblingBoxes);

        // Horizontal resize snap: edge alignment + equal-width match
        if (resizeLeft || resizeRight)
        {
            double bestDelta = EdgeSnapThreshold + 1;
            double targetL = l;
            double targetW = w;
            double rightEdge = rawLeft + rawWidth;

            void TryWidth(double candW)
            {
                if (candW < minWidth) return;
                double d = Math.Abs(rawWidth - candW);
                if (d < bestDelta)
                {
                    bestDelta = d;
                    targetW = candW;
                    targetL = resizeLeft ? rightEdge - candW : rawLeft;
                }
            }

            foreach (var sib in siblings)
            {
                // Same width as sibling
                TryWidth(sib.Width);

                if (resizeRight)
                {
                    // Right edge aligns with sibling Left, Right, or Left - gap
                    TryWidth(sib.Right - rawLeft);
                    TryWidth(sib.Left - rawLeft);
                    TryWidth(sib.Left - PreferredBoxGap - rawLeft);
                }
                else if (resizeLeft)
                {
                    // Left edge aligns with sibling Left, Right, or Right + gap
                    TryWidth(rightEdge - sib.Left);
                    TryWidth(rightEdge - sib.Right);
                    TryWidth(rightEdge - (sib.Right + PreferredBoxGap));
                }
            }

            if (bestDelta <= EdgeSnapThreshold)
            {
                l = targetL;
                w = targetW;
            }
        }

        // Vertical resize snap: edge alignment + equal-height match
        if (resizeTop || resizeBottom)
        {
            double bestDelta = EdgeSnapThreshold + 1;
            double targetT = t;
            double targetH = h;
            double bottomEdge = rawTop + rawHeight;

            void TryHeight(double candH)
            {
                if (candH < minHeight) return;
                double d = Math.Abs(rawHeight - candH);
                if (d < bestDelta)
                {
                    bestDelta = d;
                    targetH = candH;
                    targetT = resizeTop ? bottomEdge - candH : rawTop;
                }
            }

            foreach (var sib in siblings)
            {
                // Same height as sibling
                TryHeight(sib.Height);

                if (resizeBottom)
                {
                    TryHeight(sib.Bottom - rawTop);
                    TryHeight(sib.Top - rawTop);
                    TryHeight(sib.Top - PreferredBoxGap - rawTop);
                }
                else if (resizeTop)
                {
                    TryHeight(bottomEdge - sib.Top);
                    TryHeight(bottomEdge - sib.Bottom);
                    TryHeight(bottomEdge - (sib.Bottom + PreferredBoxGap));
                }
            }

            if (bestDelta <= EdgeSnapThreshold)
            {
                t = targetT;
                h = targetH;
            }
        }

        const double tol = 0.6;
        double r = l + w;
        double b = t + h;
        var activeRect = new RectBox(l, t, w, h);

        bool anyWidthMatch = false;
        bool anyHeightMatch = false;

        foreach (var sib in siblings)
        {
            double minY = Math.Min(t, sib.Top) - 10;
            double maxY = Math.Max(b, sib.Bottom) + 10;
            double minX = Math.Min(l, sib.Left) - 10;
            double maxX = Math.Max(r, sib.Right) + 10;

            if (resizeLeft && Math.Abs(l - sib.Left) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, sib.Left, minY, maxY));
            if (resizeRight && Math.Abs(r - sib.Right) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Vertical, sib.Right, minY, maxY));
            if (resizeTop && Math.Abs(t - sib.Top) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, sib.Top, minX, maxX));
            if (resizeBottom && Math.Abs(b - sib.Bottom) <= tol)
                guides.Add(new AlignmentGuide(GuideOrientation.Horizontal, sib.Bottom, minX, maxX));

            if ((resizeLeft || resizeRight) && Math.Abs(w - sib.Width) <= tol)
            {
                anyWidthMatch = true;
                badges.Add(new SizeBadge(sib, $"↔ {Math.Round(w)} px"));
            }
            if ((resizeTop || resizeBottom) && Math.Abs(h - sib.Height) <= tol)
            {
                anyHeightMatch = true;
                badges.Add(new SizeBadge(sib, $"↕ {Math.Round(h)} px"));
            }
        }

        string activeLabel = (anyWidthMatch, anyHeightMatch) switch
        {
            (true, true) => $"↔ {Math.Round(w)} × ↕ {Math.Round(h)}",
            (true, false) => $"↔ {Math.Round(w)} px",
            (false, true) => $"↕ {Math.Round(h)} px",
            _ => $"{Math.Round(w)} × {Math.Round(h)}"
        };
        badges.Add(new SizeBadge(activeRect, activeLabel));

        return new SnapResult(l, t, w, h, guides, badges);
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
