using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace BeastHub.App;

internal interface ITestInputPump:IDisposable
{
    bool Lost {get;}
}

// The raw input window owns a dedicated message loop. It never waits on the WPF window.
internal sealed class TestInputPump : ITestInputPump
{
    sealed class InputWindow(TestMouseReader reader):Forms.NativeWindow
    {
        protected override void WndProc(ref Forms.Message m)
        {
            reader.Process(m.Msg,m.WParam,m.LParam);
            base.WndProc(ref m);
        }
    }

    readonly Thread worker;
    readonly TestMouseReader reader;
    readonly ManualResetEventSlim ready=new(false);
    Dispatcher? dispatcher;
    Exception? error;
    volatile bool exited;
    bool disposed;
    public bool Lost=>reader.Lost || error!=null || exited && !disposed;
    public TestInputPump(nint device,MouseTestSession session)
    {
        reader=new(device,session);
        worker=new Thread(Run){Name="Beast Hub · Raw Input",IsBackground=true};
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        ready.Wait();
        if(error!=null){Dispose();throw new IOException("Raw Input unavailable.",error);}
    }

    void Run()
    {
        var window=new InputWindow(reader);
        try
        {
            dispatcher=Dispatcher.CurrentDispatcher;
            window.CreateHandle(new Forms.CreateParams{Caption="Beast Hub mouse test",Parent=new IntPtr(-3)});
            reader.Start(window.Handle);
            ready.Set();
            Dispatcher.Run();
        }
        catch(Exception ex){error=ex;}
        finally
        {
            exited=true;
            ready.Set();
            reader.Dispose();
            if(window.Handle!=0)window.DestroyHandle();
        }
    }

    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        if(!exited)dispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        worker.Join();
        ready.Dispose();
    }
}
