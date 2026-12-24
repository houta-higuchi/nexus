using Microsoft.AspNetCore.Mvc.ModelBinding;
using Volo.Abp.Content;

namespace Nexus.File.HttpApi.Uploads;

public sealed class PartContentBinder : IModelBinder
{
    public PartContentBinder()
    {
    }

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var request = bindingContext.HttpContext.Request;
        bindingContext.Result = ModelBindingResult.Success(
            new RemoteStreamContent(request.Body, null, request.ContentType, request.ContentLength, false));
        return Task.CompletedTask;
    }
}
