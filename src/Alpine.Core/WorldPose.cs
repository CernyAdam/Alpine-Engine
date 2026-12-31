using System.Numerics;

namespace Alpine.Core;

/// <summary>A right-handed metric position with double-precision world coordinates.</summary>
public readonly record struct WorldPosition(double X, double Y, double Z)
{
    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);

    public static WorldPosition operator +(WorldPosition a, WorldPosition b) =>
        new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static WorldPosition operator -(WorldPosition a, WorldPosition b) =>
        new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    internal WorldPosition Transform(Matrix4x4 basis) => new(
        X * basis.M11 + Y * basis.M21 + Z * basis.M31,
        X * basis.M12 + Y * basis.M22 + Z * basis.M32,
        X * basis.M13 + Y * basis.M23 + Z * basis.M33);
}

/// <summary>A row-vector affine transform with its translation stored separately from its linear basis.</summary>
public readonly record struct WorldPose
{
    private WorldPose(Matrix4x4 basis, WorldPosition position)
    {
        Basis = basis;
        Position = position;
    }

    public static WorldPose Identity { get; } = new(Matrix4x4.Identity, default);

    /// <summary>The linear part of the transform, with zero translation.</summary>
    public Matrix4x4 Basis { get; }
    public WorldPosition Position { get; }

    public bool IsFinite => Position.IsFinite && Finite(Basis);

    public WorldPosition TransformPoint(WorldPosition point) => point.Transform(Basis) + Position;

    public static WorldPose Compose(Vector3 scale, Quaternion rotation, WorldPosition translation, WorldPose parent) =>
        new(WorldTransforms.Compose(scale, rotation, Vector3.Zero, parent.Basis), parent.TransformPoint(translation));

    /// <summary>Compares the linear part with the basis tolerance and each position axis in meters.</summary>
    public bool IsCloseTo(WorldPose other, double positionToleranceMeters) =>
        CloseBasis(Basis, other.Basis) &&
        Math.Abs(Position.X - other.Position.X) <= positionToleranceMeters &&
        Math.Abs(Position.Y - other.Position.Y) <= positionToleranceMeters &&
        Math.Abs(Position.Z - other.Position.Z) <= positionToleranceMeters;

    /// <summary>Computes old world times the inverse parent in split affine form and rejects unrepresentable shear.</summary>
    public bool TryGetLocal(WorldPose parent, out Vector3 scale, out Quaternion rotation, out WorldPosition translation)
    {
        scale = default;
        rotation = default;
        translation = default;
        if (!Matrix4x4.Invert(parent.Basis, out var inverse) || !Finite(inverse))
            return false;

        var local = Basis * inverse;
        if (!Finite(local) || !Matrix4x4.Decompose(local, out scale, out rotation, out _))
            return false;

        var reconstructed = WorldTransforms.Compose(scale, rotation, Vector3.Zero, Matrix4x4.Identity);
        if (!CloseBasis(local, reconstructed))
            return false;

        translation = (Position - parent.Position).Transform(inverse);
        return translation.IsFinite;
    }

    // Compare each transformed basis axis relative to its own scale.
    public const float BasisTolerance = 1e-5f;

    private static bool CloseBasis(Matrix4x4 expected, Matrix4x4 actual) =>
        Close(new(expected.M11, expected.M12, expected.M13), new(actual.M11, actual.M12, actual.M13)) &&
        Close(new(expected.M21, expected.M22, expected.M23), new(actual.M21, actual.M22, actual.M23)) &&
        Close(new(expected.M31, expected.M32, expected.M33), new(actual.M31, actual.M32, actual.M33));

    private static bool Close(Vector3 expected, Vector3 actual) =>
        float.IsFinite(actual.X) && float.IsFinite(actual.Y) && float.IsFinite(actual.Z) &&
        Math.Abs((double)expected.X - actual.X) <= BasisTolerance * MaxAxis(expected) &&
        Math.Abs((double)expected.Y - actual.Y) <= BasisTolerance * MaxAxis(expected) &&
        Math.Abs((double)expected.Z - actual.Z) <= BasisTolerance * MaxAxis(expected);

    private static float MaxAxis(Vector3 axis) =>
        Math.Max(1e-6f, Math.Max(Math.Abs(axis.X), Math.Max(Math.Abs(axis.Y), Math.Abs(axis.Z))));

    private static bool Finite(Matrix4x4 m) =>
        float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M13) &&
        float.IsFinite(m.M21) && float.IsFinite(m.M22) && float.IsFinite(m.M23) &&
        float.IsFinite(m.M31) && float.IsFinite(m.M32) && float.IsFinite(m.M33);
}
