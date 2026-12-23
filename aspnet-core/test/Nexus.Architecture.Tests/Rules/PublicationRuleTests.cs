using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Services;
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
    [InlineData(typeof(ConventionService), false, false)]
    [InlineData(typeof(ConventionService), true, false)]
    [InlineData(typeof(InheritedService), false, false)]
    [InlineData(typeof(LocalService), true, false)]
    [InlineData(typeof(LocalService), false, false)]
    public void A_remote_contract_has_one_publication_path(Type service, bool hasController, bool expected)
    {
        var controllers = hasController ? new[] { typeof(ReportController) } : Array.Empty<Type>();
        Assert.Equal(expected, ControllerRules.HasValidPublication(typeof(IReport), service, controllers));
    }

    [Theory]
    [InlineData(typeof(Reader), true)]
    [InlineData(typeof(LocalReader), false)]
    public void Convention_requires_a_named_standard_contract_and_no_local_interfaces(Type service, bool expected)
    {
        Assert.Equal(expected, ControllerRules.HasValidPublication(typeof(IReader), service, []));
    }

    private interface IReader : IApplicationService, INexusReadOnlyAppService<string, int, PageInput>
    {
    }

    [RemoteService(true)]
    private class Reader : IReader
    {
        public Reader()
        {
        }

        public Task<string> GetAsync(int id, CancellationToken cancellationToken) => Task.FromResult("Report");

        public Task<PageResultDto<string>> GetListAsync(PageInput input, CancellationToken cancellationToken) =>
            Task.FromResult(new PageResultDto<string>(0, []));
    }

    [RemoteService(false)]
    private interface ILocal : IApplicationService
    {
    }

    [RemoteService(true)]
    private sealed class LocalReader : Reader, ILocal
    {
        public LocalReader()
        {
        }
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
