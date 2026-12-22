using System;
using Avalonia;
using Avalonia.Media;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Avalonia.Controls;

public class PathSegmentControl : DirectionalIndicatorControl
{
    private const double ArrowSize = 15;
    private const double ArcSize = 20;
    private const double EventMarkerRadius = 4;
    private const double EventMarkerSpacing = 12;
    private const double ChevronWidth = 10;
    private const double ChevronHeight = 6;
    private const double ChevronSpacing = 8;
    private const double ChevronBaseOffset = 24;
    private const double DefaultOpacity = 0.8;
    private const double PendingAttackEntryOpacity = 0.45;
    private static readonly IDashStyle PendingAttackDashStyle = new DashStyle([4, 3], 0);

    private readonly PathSegmentViewModel _segment;

    public PathSegmentControl(PathSegmentViewModel segment, Color color, bool isAnimated)
    {
        _segment = segment;

        var geometry = CreateMovementGeometry();
        var brush = new SolidColorBrush(color);
        var opacity = _segment.IsPendingAttackEntry ? PendingAttackEntryOpacity : DefaultOpacity;

        AddPath(
            geometry,
            stroke: brush,
            opacity: opacity,
            dashStyle: _segment.IsPendingAttackEntry ? PendingAttackDashStyle : null);
        AddDots(geometry, brush, opacity, isAnimated);

        // The arrows stay fully opaque and solid so the overlay still shows the MP spent.
        if (_segment.Cost > 0)
        {
            AddPath(
                CreateArrowGeometry(),
                fill: brush,
                stroke: brush,
                opacity: DefaultOpacity);
        }

        AddEventMarkers(brush);
        AddElevationIndicators(brush);

        PlaceIndicator(new Rect(
            _segment.FromX - HexCoordinatesPixelExtensions.HexWidth * 0.5,
            _segment.FromY - HexCoordinatesPixelExtensions.HexHeight * 0.5,
            HexCoordinatesPixelExtensions.HexWidth * 2,
            HexCoordinatesPixelExtensions.HexHeight * 2));
    }

    internal bool IsPendingAttackEntry => _segment.IsPendingAttackEntry;

    public void SetAnimated(bool isAnimated) => SetDotsAnimated(isAnimated);

    private void AddEventMarkers(IBrush brush)
    {
        var events = _segment.Events;
        if (events.Length == 0) return;

        var geometries = new GeometryGroup();
        for (var i = 0; i < events.Length; i++)
        {
            var cx = _segment.EndX - EventMarkerSpacing + i * EventMarkerSpacing;
            var cy = _segment.EndY + EventMarkerRadius + EventMarkerSpacing * 2;
            geometries.Children.Add(GetEventGeometry(events[i].Type, cx, cy));
        }

        AddPath(geometries, fill: brush, stroke: brush, strokeThickness: 2);
    }

    private void AddElevationIndicators(IBrush brush)
    {
        if (_segment.ElevationChange == 0) return;

        var isUp = _segment.ElevationChange > 0;
        var count = Math.Abs(_segment.ElevationChange);
        var geometries = new GeometryGroup();

        for (var i = 0; i < count; i++)
        {
            var cy = _segment.EndY - ChevronBaseOffset - i * ChevronSpacing;
            var cx = _segment.EndX + ChevronBaseOffset - ChevronSpacing;
            geometries.Children.Add(GetElevationIndicatorGeometry(isUp, cx, cy));
        }

        AddPath(geometries, stroke: brush, strokeThickness: 2);
    }

    private static Geometry GetElevationIndicatorGeometry(bool isUp, double cx, double cy)
    {
        const double halfW = ChevronWidth / 2;
        if (isUp)
        {
            return new GeometryGroup
            {
                Children =
                {
                    new LineGeometry
                    {
                        StartPoint = new Point(cx, cy - ChevronHeight / 2),
                        EndPoint = new Point(cx - halfW, cy + ChevronHeight / 2)
                    },
                    new LineGeometry
                    {
                        StartPoint = new Point(cx, cy - ChevronHeight / 2),
                        EndPoint = new Point(cx + halfW, cy + ChevronHeight / 2)
                    }
                }
            };
        }

        return new GeometryGroup
        {
            Children =
            {
                new LineGeometry
                {
                    StartPoint = new Point(cx - halfW, cy - ChevronHeight / 2),
                    EndPoint = new Point(cx, cy + ChevronHeight / 2)
                },
                new LineGeometry
                {
                    StartPoint = new Point(cx + halfW, cy - ChevronHeight / 2),
                    EndPoint = new Point(cx, cy + ChevronHeight / 2)
                }
            }
        };
    }

    private static Geometry GetEventGeometry(SegmentEventType eventType, double cx, double cy)
    {
        if (eventType == SegmentEventType.Fall)
        {
            return new GeometryGroup
            {
                Children =
                {
                    new LineGeometry
                    {
                        StartPoint = new Point(cx - EventMarkerRadius, cy - EventMarkerRadius),
                        EndPoint = new Point(cx + EventMarkerRadius, cy + EventMarkerRadius)
                    },
                    new LineGeometry
                    {
                        StartPoint = new Point(cx + EventMarkerRadius, cy - EventMarkerRadius),
                        EndPoint = new Point(cx - EventMarkerRadius, cy + EventMarkerRadius)
                    }
                }
            };
        }

        return new EllipseGeometry
        {
            Center = new Point(cx, cy),
            RadiusX = EventMarkerRadius,
            RadiusY = EventMarkerRadius
        };
    }

    private Geometry CreateMovementGeometry()
    {
        var geometry = new GeometryGroup();

        if (_segment.IsTurn)
        {
            var arcGeometry = new StreamGeometry();
            using (var context = arcGeometry.Open())
            {
                var sweepAngle = _segment.TurnAngleSweep * Math.PI / 180;

                context.BeginFigure(
                    new Point(_segment.StartX, _segment.StartY),
                    false);

                context.ArcTo(
                    new Point(_segment.EndX, _segment.EndY),
                    new Size(ArcSize, ArcSize),
                    0,
                    false,
                    sweepAngle > 0 ? SweepDirection.Clockwise : SweepDirection.CounterClockwise
                );
            }
            geometry.Children.Add(arcGeometry);
        }
        else
        {
            geometry.Children.Add(new LineGeometry
            {
                StartPoint = new Point(_segment.StartX, _segment.StartY),
                EndPoint = new Point(_segment.EndX, _segment.EndY)
            });
        }

        return geometry;
    }

    private Geometry CreateArrowGeometry()
    {
        var geometry = new GeometryGroup();

        var dirX = _segment.ArrowDirectionVector.X;
        var dirY = _segment.ArrowDirectionVector.Y;
        var endPoint = new Point(_segment.EndX, _segment.EndY);

        for (var i = 0; i < _segment.Cost; i++)
        {
            var arrowOffset = i * (ArrowSize * 0.5); // Each subsequent arrow is moved back by half-arrow length
            var arrowEndPoint = new Point(
                endPoint.X - arrowOffset * dirX,
                endPoint.Y - arrowOffset * dirY
            );

            var arrowGeometry = new StreamGeometry();
            using (var context = arrowGeometry.Open())
            {
                // Calculate arrow points
                var leftPoint = new Point(
                    arrowEndPoint.X - ArrowSize * (dirX * 0.866 - dirY * 0.5),
                    arrowEndPoint.Y - ArrowSize * (dirY * 0.866 + dirX * 0.5)
                );
                var rightPoint = new Point(
                    arrowEndPoint.X - ArrowSize * (dirX * 0.866 + dirY * 0.5),
                    arrowEndPoint.Y - ArrowSize * (dirY * 0.866 - dirX * 0.5)
                );

                context.BeginFigure(arrowEndPoint);
                context.LineTo(leftPoint);
                context.LineTo(rightPoint);
                context.LineTo(arrowEndPoint);
                context.EndFigure(true);
                context.SetFillRule(FillRule.NonZero);
            }
            geometry.Children.Add(arrowGeometry);
        }

        return geometry;
    }
}
