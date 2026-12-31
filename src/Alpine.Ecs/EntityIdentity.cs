namespace Alpine.Ecs;

public readonly record struct WorldId
{
    private readonly Guid value;

    internal WorldId(Guid value) => this.value = value;

    public bool IsValid => value != Guid.Empty;

    public override string ToString() => value.ToString();
}

public readonly record struct LocalEntityHandle(int Index, uint Generation)
{
    public bool IsValid => Index >= 0 && Generation != 0;
}

public readonly record struct EntityReference(WorldId World, LocalEntityHandle Local)
{
    public bool IsValid => World.IsValid && Local.IsValid;
}

public readonly record struct PersistentEntityId(Guid Value)
{
    public bool IsValid => Value != Guid.Empty;
}
