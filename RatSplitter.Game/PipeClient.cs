using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;

namespace RatSplitter.Game;

public class PipeClient : IDisposable
{
    private readonly NamedPipeClientStream _client = new(".", PipeServer.Name, PipeDirection.In);

    public Message BlockAndRead()
    {
        if (!_client.IsConnected)
            _client.Connect();

        using var reader = new StreamReader(_client);
        string? temp = null;
        while ((temp = reader.ReadLine()) == null)
            Thread.Sleep(10);

        return (Message)int.Parse(temp);
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}