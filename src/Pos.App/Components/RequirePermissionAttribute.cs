using Pos.Core;

namespace Pos.App.Components;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class RequirePermissionAttribute(PosPermission permission) : Attribute
{
    public PosPermission Permission { get; } = permission;
}

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class RequireAnyPermissionAttribute(params PosPermission[] permissions) : Attribute
{
    public IReadOnlyList<PosPermission> Permissions { get; } = permissions;
}
