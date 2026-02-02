using System;
using System.Collections;
using System.IO;
using System.Net.Sockets;

namespace RatSplitter.Game;

public class LiveSplitClient : IDisposable
{
    public TcpClient Client { get; set; }

    public bool Connected => Client.Connected;

    private readonly string _hostname;
    private readonly int _port;
    private StreamWriter? _writer;
    private bool _hasResetSinceLastStart;

    /*private readonly Thread _clientThread;
    private volatile bool _process = true;
    private readonly ConcurrentQueue<string> _messageQueue = new();*/

    public LiveSplitClient(string hostname, int port)
    {
        _port = port;
        _hostname = hostname;
        Client = new TcpClient();
        //_clientThread = new Thread(Connect);
    }

    public void Connect()
    {
        Client.Connect(_hostname, _port);
        _writer = new StreamWriter(Client.GetStream());
        Console.WriteLine($"LiveSplitClient Connected");

        /*while (_process)
        {
            SpinWait.SpinUntil(() => !_messageQueue.IsEmpty || !_process);
            if (!_process || _messageQueue.IsEmpty || !_messageQueue.TryDequeue(out var nextMessage))
                continue;
            
            QueueCommand(nextMessage);
            Console.WriteLine($"Sending LiveSplit Command: {nextMessage}");
            writer.WriteLine(nextMessage);
        }*/
    }

    /*public void StartClient()
    {
        _clientThread.Start();
        Plugin._logger?.LogInfo($"LiveSplitClient Started");
    }*/

    public IEnumerator WaitForConnectedRoutine(Action? callback = null)
    {
        var task = Client.ConnectAsync(_hostname, _port);
        while (!task.IsCompleted)
            yield return null;

        callback?.Invoke();
    }

    private void QueueCommand(string command)
    {
        Plugin._logger?.LogInfo($"Queueing LiveSplit Command: '{command}'");
        _writer.WriteLine(command);
        _writer.Flush();

        /*using (var reader = new StreamReader(stream))
        {
            await reader.ReadToEndAsync();
        }*/
    }

    public void StartOrSplit()
    {
        QueueCommand("startorsplit");
        _hasResetSinceLastStart = false;
    }

    public void StartTimer()
    {
        QueueCommand("starttimer");
        _hasResetSinceLastStart = false;
    }

    public void InitGameTime() => QueueCommand("initgametime");
    public void PauseGameTime() => QueueCommand("pausegametime");
    public void UnPauseGameTime() => QueueCommand("unpausegametime");
    public void Reset(bool force = false)
    {
        if (!force && _hasResetSinceLastStart)
            return;
        
        QueueCommand("reset");
        _hasResetSinceLastStart = true;
    }

    public void StopTimer() => QueueCommand("stoptimer");

    public void Dispose()
    {
        _writer?.Dispose();
        Client.Dispose();
    }
}