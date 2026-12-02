using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;

namespace GenericClickerGame;

public class Hitbox
{
    public static bool DebugVisible { get; set; }

    public List<Vector2> Offsets { get; }

    private readonly List<(int A, int B)> _edges;

    public IEnumerable<(int A, int B)> Edges => _edges;

    public Hitbox(List<Vector2> points)
    {
        Offsets = new List<Vector2>(points);
        _edges = new List<(int, int)>();

        for (int i = 0; i < Offsets.Count; i++)
        {
            int next = (i + 1) % Offsets.Count;
            _edges.Add((i, next));
        }
    }

    public Vector2[] GetPoints(Vector2 origin)
    {
        return GetPoints(origin, origin, 1f);
    }

    public Vector2[] GetPoints(Vector2 origin, Vector2 pivot, float scale)
    {
        var result = new Vector2[Offsets.Count];

        for (int i = 0; i < Offsets.Count; i++)
        {
            Vector2 worldPoint = origin + Offsets[i];
            result[i] = pivot + (worldPoint - pivot) * scale;
        }

        return result;
    }

    public bool Contains(Vector2 point, Vector2 origin)
    {
        return Contains(point, origin, origin, 1f);
    }

    public bool Contains(Vector2 point, Vector2 origin, Vector2 pivot, float scale)
    {
        var points = GetPoints(origin, pivot, scale);
        bool inside = false;

        for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
        {
            var pi = points[i];
            var pj = points[j];

            bool intersects = ((pi.Y > point.Y) != (pj.Y > point.Y)) &&
                (point.X < (pj.X - pi.X) * (point.Y - pi.Y) / (pj.Y - pi.Y) + pi.X);

            if (intersects)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    public void AddEdge(int a, int b)
    {
        if (a == b || a < 0 || b < 0 || a >= Offsets.Count || b >= Offsets.Count)
        {
            return;
        }

        if (_edges.Any(e => (e.A == a && e.B == b) || (e.A == b && e.B == a)))
        {
            return;
        }

        _edges.Add((a, b));
    }

    public bool HasAnyEdge(int index) => _edges.Any(e => e.A == index || e.B == index);

    public void SeparatePoint(int index)
    {
        _edges.RemoveAll(e => e.A == index || e.B == index);
    }

    public void AddAbsolutePoint(Vector2 absolutePosition, Vector2 origin)
    {
        Offsets.Add(absolutePosition - origin);
        int newIndex = Offsets.Count - 1;

        if (newIndex > 0)
        {
            _edges.Add((newIndex - 1, newIndex));
        }
    }

    public void RemovePointAt(int index)
    {
        if (index < 0 || index >= Offsets.Count)
        {
            return;
        }

        Offsets.RemoveAt(index);

        var reindexed = new List<(int, int)>();

        foreach (var edge in _edges)
        {
            if (edge.A == index || edge.B == index)
            {
                continue;
            }

            int a = edge.A > index ? edge.A - 1 : edge.A;
            int b = edge.B > index ? edge.B - 1 : edge.B;
            reindexed.Add((a, b));
        }

        _edges.Clear();
        _edges.AddRange(reindexed);
    }
}