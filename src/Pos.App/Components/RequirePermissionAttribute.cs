using Pos.Core;

namespace Pos.App.Components;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class RequirePermissionAttribute(PosPermission permission) : Attribute
{
    public PosPermission Permission { get; } = permission;
}
