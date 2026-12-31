using System.Net;

namespace FlyleafLib.MediaPlayer.Translation.Services;

// 已知的服务不可用、限流等失败，供界面显示可理解的说明，不弹出内部堆栈。
public sealed class TranslationServiceException : TranslationException
{
    public HttpStatusCode? StatusCode { get; }

    public TranslationServiceException(string message, HttpStatusCode? status = null) : base(message)
    {
        StatusCode = status;
        if (status.HasValue) Data["status_code"] = ((int)status.Value).ToString();
    }
}
