using System.Numerics;

namespace Alpine.Core;

/// <summary>Right-handed local coordinates in meters, with +X right, +Y up, and −Z forward.</summary>
public static class WorldTransforms
{
    // System.Numerics applies row vectors from left to right.
    public static Matrix4x4 Compose(Vector3 scale, Quaternion rotation, Vector3 translation, Matrix4x4 parent) =>
        Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) *
        Matrix4x4.CreateTranslation(translation) * parent;
}
