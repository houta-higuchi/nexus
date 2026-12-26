using Nexus.File.Permissions;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Nexus.Application.Authorization;
using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Tasks;

public sealed class BatchAuthorization
{
    private readonly IConfiguration _configuration;
    private readonly bool _enabled;
    private readonly HttpClient _client;
    private readonly IConfiguration _settings;
    private readonly IFileBatchGrants[] _grants;

    public BatchAuthorization(HttpClient client, IConfiguration settings, IEnumerable<IFileBatchGrants> grants)
    {
        _configuration = settings;
        _client = client;
        _settings = settings.GetSection("File:Authorization");
        _enabled = client.BaseAddress != null || _settings.GetChildren().Any();
        _grants = grants.ToArray();
    }

    public bool Enabled { get { return _enabled; } }

    public async Task BindAsync(FileTask task, string action, string bearer, CancellationToken ct)
    {
        try
        {
            var proof = await Executor("Submit", action).SubmitAsync(task.Id, bearer, ct);
            task.BindInitiator(proof);
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new BusinessException(FileTaskErrorCodes.Denied);
        }
        catch (HttpRequestException)
        {
            throw new BusinessException(UploadErrorCodes.SessionUnavailable);
        }
    }

    public async Task RunAsync(FileTask task, BatchFilesInput input, Func<Guid[]?, Task> execute, CancellationToken ct)
    {
        var proof = task.InitiatorProof();
        if (!Enabled && proof == null && !FileCutover.IsRetired(_configuration))
        {
            await execute(null);
            return;
        }
        if (!Enabled || string.IsNullOrWhiteSpace(proof) || _grants.Length != 1)
            throw new BusinessException(FileTaskErrorCodes.Denied);
        var worker = Executor("Worker", input.Operation);
        try
        {
            await worker.RunUserAsync(task.Id, proof, async () =>
            {
                var actor = worker.Current!.Actor;
                if (task.CreatorId != actor) throw new BusinessException(FileTaskErrorCodes.Denied);
                // The adapter cannot mutate the operation or its targets after authorization.
                var request = JsonSerializer.Deserialize<BatchFilesInput>(task.Payload!)!;
                var ids = await _grants[0].ResolveAsync(actor, request, ct)
                    ?? throw new BusinessException(FileTaskErrorCodes.Denied);
                await execute(ids.Distinct().ToArray());
            }, ct);
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new BusinessException(FileTaskErrorCodes.Denied);
        }
    }

    private TaskAuthorization Executor(string stage, string action)
    {
        var api = "Run." + action;
        return new TaskAuthorization(_client, _settings[stage + ":" + action] ?? "", "File", api, api,
            _settings["Revision"] ?? "");
    }
}
