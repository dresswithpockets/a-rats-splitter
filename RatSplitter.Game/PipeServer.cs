using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;

namespace RatSplitter.Game;

public class PipeServer : IDisposable
{
    public const string Name = "org.dresswithpockets.aratslife.autosplitter";
    
    private readonly NamedPipeServerStream _server = new(Name, PipeDirection.Out);
    private readonly Queue<Message> _messageQueue = new();
    private bool _process = true;

    public IEnumerator WaitForConnectRoutine()
    {
        var task = _server.WaitForConnectionAsync();
        while (!task.IsCompleted)
            yield return null;
    }

    public IEnumerator ProcessMessagesRoutine()
    {
        while (_process)
        {
            while (_messageQueue.Count > 0)
            {
                var next = _messageQueue.Dequeue();
                using var writer = new StreamWriter(_server);
                var task = writer.WriteLineAsync(((int)next).ToString());
                while (!task.IsCompleted)
                    yield return null;
            }
            yield return null;
        }
    }

    public void QueueMessage(Message message)
    {
        _messageQueue.Enqueue(message);
    }

    public void Dispose()
    {
        _process = false;
        _server.Dispose();
    }
}