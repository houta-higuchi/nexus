using Nexus.Domain.Shared.Authorization;

namespace Nexus.Application.Authorization;

public readonly struct FieldRead
{
    // Preserve conflicts across further unions. An independent plain grant can still win.
    private enum Level { Hidden, Conflict, Masked, Plain }
    private readonly Level level;
    private readonly string? mask;

    private FieldRead(Level level, string? mask = null)
    {
        this.level = level;
        this.mask = mask;
    }

    public static FieldRead For(string classification, string ceiling, string? grant = null, string? mask = null)
    {
        if (classification is not ("ordinary" or "controlled" or "sensitive") ||
            ceiling is not ("plain" or "masked")) return default;
        if (classification == "ordinary") grant ??= ceiling;
        if (ceiling == "plain" && grant == "plain") return new FieldRead(Level.Plain);
        return grant is "plain" or "masked" && mask != null && FieldMasks.Names.Contains(mask)
            ? new FieldRead(Level.Masked, mask) : default;
    }

    public (string Read, string? Mask) Describe() => level switch
    {
        Level.Plain => ("plain", null),
        Level.Masked => ("masked", mask),
        _ => ("hidden", null)
    };

    internal FieldRead Union(FieldRead other)
    {
        if (level == Level.Plain || other.level == Level.Hidden) return this;
        if (other.level == Level.Plain || level == Level.Hidden) return other;
        return mask == other.mask ? this : new FieldRead(Level.Conflict);
    }

    internal FieldRead Intersect(FieldRead other)
    {
        if (level == Level.Plain) return other;
        if (other.level == Level.Plain) return this;
        return mask == other.mask ? this : default;
    }

    internal bool IsPlain { get { return level == Level.Plain; } }
    internal bool IsMasked { get { return level == Level.Masked; } }

    internal bool TryRead(object? raw, out object? value)
    {
        value = null;
        if (level == Level.Plain) value = raw;
        else if (level == Level.Masked && raw is string text) value = FieldMasks.Apply(mask!, text);
        else return level == Level.Masked && raw == null;
        return true;
    }
}
