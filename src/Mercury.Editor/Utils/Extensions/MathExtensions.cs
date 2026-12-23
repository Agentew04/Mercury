using System;
using System.Numerics;
using Avalonia;

namespace Mercury.Editor.Utils.Extensions;

public static class MathExtensions {
    extension(Math) {
        public static bool Approximately(double a, double b) {
            const double epsilon = 0.1;
            double diff = a - b;
            if (diff < 0) diff = -diff;
            return diff < epsilon;
        }
    }
    
    extension(MathF) {
        public static bool Approximately(float a, float b) {
            const double epsilon = 0.1;
            double diff = a - b;
            if (diff < 0) diff = -diff;
            return diff < epsilon;
        }
    }

    extension(Point point) {
        public Vector2 ToVector2() {
            return new Vector2((float)point.X, (float)point.Y);
        }
    }

    extension(Vector2 vector2) {
        public Point ToPoint() {
            return new Point(vector2.X, vector2.Y);
        }
    }
}