using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Avalonia.Controls;

public class PathSegmentControl : Panel, IDisposable
{
    private readonly PathSegmentViewModel _segment;
    private readonly DirectionalDotsControl _directionalDots;
    private bool _disposed;
    private const double StrokeThickness = 2;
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

    public PathSegmentControl(PathSegmentViewModel segment, Color color)
    {
        _segment = segment;

        Width = HexCoordinatesPixelExtensions.HexWidth * 2;
        Height = HexCoordinatesPixelExtensions.HexHeight * 2;
        var geometry = CreateMovementGeometry();
        var brush = new SolidColorBrush(color);
        var opacity = _segment.IsPendingAttackEntry ? PendingAttackEntryOpacity : DefaultOpacity;
        var path = new Path
        {
            Stroke = brush,
            StrokeThickness = StrokeThickness,
            Opacity = opacity,
            Data = geometry
        };

        if (_segment.IsPendingAttackEntry)
        {
            // The unit waits in the approach hex until the attack resolves, so the target-entry
            // stretch reads as intent rather than as executed movement.
            path.StrokeDashArray = [4, 3];
        }

        Children.Add(path);
        _directionalDots = new DirectionalDotsControl(geometry, brush, opacity);
        Children.Add(_directionalDots);

        // The arrows stay fully opaque and solid so the overlay still shows the MP spent.
        if (_segment.Cost > 0)
        {
            Children.Add(new Path
            {
                Stroke = new SolidColorBrush(color),
                StrokeThickness = StrokeThickness,
                Fill = new SolidColorBrush(color),
                Opacity = DefaultOpacity,
                Data = CreateArrowGeometry()
            });
        }

        AddEventMarkers(color);
        AddElevationIndicators(color);

        SetValue(Canvas.LeftProperty, _segment.FromX - HexCoordinatesPixelExtensions.HexWidth*0.5);
        SetValue(Canvas.TopProperty, _segment.FromY - HexCoordinatesPixelExtensions.HexHeight*0.5);
    }

    internal bool IsPendingAttackEntry => _segment.IsPendingAttackEntry;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _directionalDots.Dispose();
    }

    private void AddEventMarkers(Color color)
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

        Children.Add(new Path
        {
            Fill = new SolidColorBrush(color),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 2,
            Data = geometries
        });
    }

    private void AddElevationIndicators(Color color)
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

        Children.Add(new Path
        {
            Stroke = new SolidColorBrush(color),
            StrokeThickness = 2,
            Data = geometries
        });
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
