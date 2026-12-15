using System.Windows;
using System.Windows.Threading;

namespace FlyleafLib.MediaPlayer;

public sealed class ASRDispatcherFixture : IDisposable
{
    private readonly Thread _thread;
    private readonly Dispatcher _dispatcher;

    public ASRDispatcherFixture()
    {
        TaskCompletionSource<Dispatcher> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() =>
        {
            try
            {
                // Release 与 Debug 均使用真实调度线程，不创建或显示窗口。
                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Dispatcher previousDispatcher = Utils.uiDispatcher;
                Utils.uiDispatcher = application.Dispatcher;
                try
                {
                    ready.TrySetResult(application.Dispatcher);
                    application.Run();
                }
                finally
                {
                    Utils.uiDispatcher = previousDispatcher;
                }
            }
            catch (Exception exception)
            {
                ready.TrySetException(exception);
            }
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _dispatcher = ready.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    }

    public bool CheckAccess() => _dispatcher.CheckAccess();

    public void Dispose()
    {
        // 测试结束后关闭独立应用，避免遗留调度线程。
        _dispatcher.Invoke(() => Application.Current.Shutdown());
        if (!_thread.Join(TimeSpan.FromSeconds(5)))
            throw new TimeoutException("ASR 测试调度线程未按时退出。");
    }
}
