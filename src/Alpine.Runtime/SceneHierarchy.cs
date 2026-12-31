using System.Numerics;
using Alpine.Core;
using Alpine.Scenes;

namespace Alpine.Runtime;

internal sealed class SceneHierarchy
{
    private const float LocalLimit = 100_000;
    private const double ReparentPositionToleranceMeters = 0.005;
    private readonly Dictionary<SceneNodeAddress, Node> nodes;
    private readonly List<Node> roots = [];

    internal SceneHierarchy(IEnumerable<(SceneActivationNode Source, SceneTransform Transform, SceneFlags Flags)> source)
    {
        nodes = new();
        foreach (var (node, transform, flags) in source)
            nodes.Add(node.Address, new Node(node.Address, LocalPose.Create(transform, node.Parent is null), flags));

        foreach (var (node, _, _) in source)
        {
            var child = nodes[node.Address];
            var parent = node.Parent is { } address ? nodes[address] : null;
            Attach(child, parent);
        }

        foreach (var root in roots)
            if (!TryUpdate(root, null, root.Local, root.Flags))
                throw new InvalidOperationException($"Scene transform overflow at {root.Address}.");
        Changed = true;
    }

    internal int TransformUpdates { get; private set; }
    internal bool Changed { get; private set; }

    internal IEnumerable<Node> ParentFirst()
    {
        var pending = new Queue<Node>(roots);
        while (pending.TryDequeue(out var node))
        {
            yield return node;
            foreach (var child in node.Children)
                pending.Enqueue(child);
        }
    }

    internal bool SetLocal(SceneNodeAddress address, SceneTransform transform)
    {
        var node = nodes[address];
        var local = LocalPose.Create(transform, node.Parent is null);
        return node.Local == local || TryUpdate(node, node.Parent, local, node.Flags);
    }

    internal void SetFlags(SceneNodeAddress address, SceneFlags flags)
    {
        var node = nodes[address];
        if (node.Flags == flags)
            return;

        if (node.Flags.RuntimeActive != flags.RuntimeActive)
        {
            var pending = new Queue<Node>();
            pending.Enqueue(node);
            while (pending.TryDequeue(out var next))
            {
                next.Active = (next == node ? flags.RuntimeActive : next.Flags.RuntimeActive) &&
                    (next.Parent?.Active ?? true);
                foreach (var child in next.Children)
                    pending.Enqueue(child);
            }
        }
        node.Flags = flags;
        Changed = true;
    }

    internal SceneReparentResult Reparent(SceneNodeAddress address, SceneNodeAddress? parentAddress, bool preserveWorld)
    {
        var node = nodes[address];
        var parent = parentAddress is { } target ? nodes[target] : null;
        if (node.Parent == parent)
            return SceneReparentResult.NoChange;
        for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
            if (ancestor == node)
                return SceneReparentResult.Cycle;

        var transform = node.Local.Transform;
        if (preserveWorld)
        {
            if (!node.World.TryGetLocal(parent?.World ?? WorldPose.Identity, out var scale, out var rotation,
                    out var translation))
                return SceneReparentResult.Unrepresentable;
            transform = new SceneTransform(translation, rotation, scale);
        }
        if (!LocalPose.TryCreate(transform, parent is null, out var local))
            return SceneReparentResult.Unrepresentable;
        if (preserveWorld && !node.World.IsCloseTo(local.Compose(parent?.World ?? WorldPose.Identity),
                ReparentPositionToleranceMeters))
            return SceneReparentResult.Unrepresentable;
        if (!TryUpdate(node, parent, local, node.Flags))
            return SceneReparentResult.Unrepresentable;

        (node.Parent?.Children ?? roots).Remove(node);
        Attach(node, parent);
        return SceneReparentResult.Applied;
    }

    internal void Published()
    {
        TransformUpdates = 0;
        Changed = false;
    }

    private void Attach(Node node, Node? parent)
    {
        node.Parent = parent;
        (parent?.Children ?? roots).Add(node);
    }

    private bool TryUpdate(Node node, Node? parent, LocalPose local, SceneFlags flags)
    {
        var pending = new List<(Node Node, WorldPose Pose, bool Active)>();
        var pose = local.Compose(parent?.World ?? WorldPose.Identity);
        pending.Add((node, pose, flags.RuntimeActive && (parent?.Active ?? true)));
        for (int i = 0; i < pending.Count; i++)
        {
            var next = pending[i];
            if (!next.Pose.IsFinite)
                return false;
            foreach (var child in next.Node.Children)
                pending.Add((child, child.Local.Compose(next.Pose), child.Flags.RuntimeActive && next.Active));
        }

        node.Local = local;
        foreach (var (updated, world, active) in pending)
        {
            updated.World = world;
            updated.Active = active;
        }
        TransformUpdates += pending.Count;
        Changed = true;
        return true;
    }

    internal sealed class Node(SceneNodeAddress address, LocalPose local, SceneFlags flags)
    {
        internal SceneNodeAddress Address { get; } = address;
        internal Node? Parent { get; set; }
        internal List<Node> Children { get; } = [];
        internal LocalPose Local { get; set; } = local;
        internal SceneFlags Flags { get; set; } = flags;
        internal WorldPose World { get; set; }
        internal bool Active { get; set; }
    }

    internal readonly record struct LocalPose(WorldPosition Root, Vector3 Offset, Quaternion Rotation, Vector3 Scale)
    {
        internal SceneTransform Transform => new(Root + new WorldPosition(Offset.X, Offset.Y, Offset.Z), Rotation, Scale);

        internal WorldPose Compose(WorldPose parent) => WorldPose.Compose(Scale, Rotation, Transform.Position, parent);

        internal static LocalPose Create(SceneTransform transform, bool root) =>
            TryCreate(transform, root, out var local) ? local :
                throw new ArgumentOutOfRangeException(nameof(transform), transform, "Invalid or out-of-range scene transform.");

        internal static bool TryCreate(SceneTransform transform, bool root, out LocalPose local)
        {
            local = default;
            var (position, rotation, scale) = transform;
            var length = rotation.LengthSquared();
            if (!position.IsFinite || !float.IsFinite(length) || length < 1e-12f ||
                !Bounded(scale.X) || !Bounded(scale.Y) || !Bounded(scale.Z) ||
                (!root && (!Bounded(position.X) || !Bounded(position.Y) || !Bounded(position.Z))))
                return false;

            local = new(root ? position : default,
                root ? default : new Vector3((float)position.X, (float)position.Y, (float)position.Z),
                Math.Abs(length - 1) <= 1e-6f ? rotation : Quaternion.Normalize(rotation), scale);
            return true;
        }

        private static bool Bounded(double value) => Math.Abs(value) <= LocalLimit;
    }
}
