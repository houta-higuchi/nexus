using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Http;

namespace Nexus.File.HttpApi;

// ABP 默认异常过滤器不处理文件结果。开始输出之后由服务器中断传输。
public sealed class DownloadExceptionFilter : IExceptionFilter
{
    private readonly IHttpExceptionStatusCodeFinder _codes;
    private readonly IExceptionToErrorInfoConverter _errors;

    public DownloadExceptionFilter(IHttpExceptionStatusCodeFinder codes, IExceptionToErrorInfoConverter errors)
    {
        _codes = codes;
        _errors = errors;
    }

    public void OnException(ExceptionContext context)
    {
        var http = context.HttpContext;
        if (http.Response.HasStarted || http.RequestAborted.IsCancellationRequested) return;
        context.Result = new JsonResult(new RemoteServiceErrorResponse(_errors.Convert(context.Exception)))
        {
            StatusCode = (int)_codes.GetStatusCode(http, context.Exception)
        };
        context.ExceptionHandled = true;
    }
}
