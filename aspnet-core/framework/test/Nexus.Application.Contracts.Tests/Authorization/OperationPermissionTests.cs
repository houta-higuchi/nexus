using Nexus.Application.Contracts.Authorization;
using Xunit;

namespace Nexus.Application.Contracts.Tests.Authorization;

public class OperationPermissionTests
{
    public OperationPermissionTests()
    {
    }

    private interface IActions
    {
        [OperationPermission("Edit", "Assign", DeniedAction = "AssignmentDenied")]
        void Assign();

        void Undeclared();

        [OperationPermission]
        void Empty();
    }

    [Fact]
    public void Only_a_declared_operation_with_all_permissions_is_granted()
    {
        var operation = OperationPermissionAttribute.Find<IActions>(nameof(IActions.Assign));
        Assert.NotNull(operation);
        Assert.False(operation.IsGranted(["Edit"]));
        Assert.False(operation.IsGranted(["Assign"]));
        Assert.False(operation.IsGranted(["edit", "Assign"]));
        Assert.True(operation.IsGranted(["Assign", "Edit"]));
        Assert.Null(OperationPermissionAttribute.Find<IActions>(nameof(IActions.Undeclared)));
        Assert.Null(OperationPermissionAttribute.Find<IActions>(nameof(IActions.Empty)));
        Assert.Null(OperationPermissionAttribute.Find<IActions>("Unknown"));
    }

    private sealed class Actions : IActions
    {
        public Actions()
        {
        }

        public void Assign() { }
        public void Undeclared() { }
        public void Empty() { }
        public void Unrelated() { }
    }

    [Fact]
    public void Endpoint_uses_the_contract_requirement_and_only_its_declared_denial_action()
    {
        OperationPermissionAttribute? For(string name) =>
            OperationPermissionAttribute.FindForImplementation<IActions>(typeof(Actions).GetMethod(name)!);

        var operation = For(nameof(Actions.Assign));
        Assert.NotNull(operation);
        Assert.Equal("AssignmentDenied", operation.DeniedAction);
        Assert.False(operation.IsGranted(["Edit"]));
        Assert.Null(For(nameof(Actions.Unrelated)));
        Assert.Null(For(nameof(Actions.Undeclared)));
    }
}
