using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Xunit;

namespace Nexus.Architecture.Tests.Rules;

public sealed class PublicationRuleTests
{
    public PublicationRuleTests()
    {
    }

    [Theory]
    [InlineData(typeof(ExplicitService), true, true)]
    [InlineData(typeof(ExplicitService), false, false)]
    [InlineData(typeof(ConventionService), false, true)]
    [InlineData(typeof(ConventionService), true, false)]
    [InlineData(typeof(InheritedService), false, false)]
    [InlineData(typeof(LocalService), true, false)]
    [InlineData(typeof(LocalService), false, false)]
    public void A_remote_contract_has_one_publication_path(Type service, bool hasController, bool expected)
    {
        var controllers = hasController ? new[] { typeof(ReportController) } : Array.Empty<Type>();
        Assert.Equal(expected, ControllerRules.HasValidPublication(typeof(IReport), service, controllers));
    }

    internal interface IReport : IApplicationService
    {
        Task ReadAsync();
    }

    internal sealed class ReportController : ControllerBase, IReport
    {
        private readonly IReport report;

        public ReportController(IReport report)
        {
            this.report = report;
        }

        public Task ReadAsync() => report.ReadAsync();
    }

    private class ExplicitService : IReport
    {
        public ExplicitService()
        {
        }

        public Task ReadAsync() => Task.CompletedTask;
    }

    [RemoteService(true)]
    private class ConventionService : ExplicitService
    {
        public ConventionService()
        {
        }
    }

    private sealed class InheritedService : ConventionService
    {
        public InheritedService()
        {
        }
    }

    [RemoteService(false)]
    private sealed class LocalService : ExplicitService
    {
        public LocalService()
        {
        }
    }

    [Theory]
    [InlineData(typeof(IReport), true)]
    [InlineData(typeof(IEntityResult), false)]
    [InlineData(typeof(IEntityInput), false)]
    [InlineData(typeof(IQueryResult), false)]
    public void Application_contracts_do_not_expose_entities_or_queries(Type contract, bool valid)
    {
        Assert.Equal(valid, ControllerRules.HasValidContract(contract));
    }

    private interface IEntityResult : IApplicationService
    {
        Task<List<Volo.Abp.Domain.Entities.IEntity>> ReadAsync();
    }

    private interface IEntityInput : IApplicationService
    {
        Task SaveAsync(Envelope input);
    }

    private sealed class Envelope
    {
        public Envelope()
        {
        }

        public Volo.Abp.Domain.Entities.IEntity? Item
        {
            get { return null; }
        }
    }

    private interface IQueryResult : IApplicationService
    {
        IQueryable<int> Read();
    }
}
