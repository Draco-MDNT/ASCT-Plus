using System;
using System.Buffers.Binary;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ARKServerCreationTool
{
    /// <summary>
    /// Minimal Source-style RCON client, which is what ARK: Survival Ascended uses.
    /// </summary>
    internal sealed class RconClient : IDisposable
    {
        private const int SERVERDATA_AUTH = 3;
        private const int SERVERDATA_AUTH_RESPONSE = 2;
        private const int SERVERDATA_EXECCOMMAND = 2;

        private readonly TcpClient client = new TcpClient();
        private NetworkStream? stream;
        private int nextId = 1;

        /// <summary>
        /// Connects, authenticates, runs one command and returns the server's reply.
        /// </summary>
        public static async Task<string> SendCommandAsync(string host, int port, string password, string command, int timeoutMs)
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            using var rcon = new RconClient();

            try
            {
                await rcon.ConnectAsync(host, port, password, cts.Token);
                return await rcon.ExecuteAsync(command, cts.Token);
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"RCON command \"{command}\" timed out after {timeoutMs / 1000} seconds.");
            }
        }

        private async Task ConnectAsync(string host, int port, string password, CancellationToken ct)
        {
            await client.ConnectAsync(host, port, ct);
            stream = client.GetStream();

            int authId = await SendPacketAsync(SERVERDATA_AUTH, password, ct);

            // Some servers send an empty response packet before the auth response, so read until we get the auth reply.
            for (int i = 0; i < 4; i++)
            {
                var (id, type, _) = await ReadPacketAsync(ct);

                if (type == SERVERDATA_AUTH_RESPONSE)
                {
                    if (id == -1)
                    {
                        throw new UnauthorizedAccessException("The server rejected the RCON (admin) password.");
                    }

                    if (id == authId)
                    {
                        return;
                    }
                }
            }

            throw new IOException("The server did not send a valid RCON authentication response.");
        }

        private async Task<string> ExecuteAsync(string command, CancellationToken ct)
        {
            int commandId = await SendPacketAsync(SERVERDATA_EXECCOMMAND, command, ct);

            for (int i = 0; i < 4; i++)
            {
                var (id, _, body) = await ReadPacketAsync(ct);

                if (id == commandId)
                {
                    return body.Trim();
                }
            }

            return string.Empty;
        }

        private async Task<int> SendPacketAsync(int type, string body, CancellationToken ct)
        {
            int id = nextId++;
            byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
            int size = 4 + 4 + bodyBytes.Length + 2; // id + type + body + two null terminators

            byte[] packet = new byte[4 + size];
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(0), size);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), id);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(8), type);
            bodyBytes.CopyTo(packet, 12);
            // The last two bytes are already 0

            await stream!.WriteAsync(packet, ct);
            await stream.FlushAsync(ct);

            return id;
        }

        private async Task<(int id, int type, string body)> ReadPacketAsync(CancellationToken ct)
        {
            byte[] sizeBuffer = new byte[4];
            await stream!.ReadExactlyAsync(sizeBuffer, ct);
            int size = BinaryPrimitives.ReadInt32LittleEndian(sizeBuffer);

            if (size < 10 || size > 1024 * 1024)
            {
                throw new IOException($"Received an invalid RCON packet (size {size}).");
            }

            byte[] data = new byte[size];
            await stream.ReadExactlyAsync(data, ct);

            int id = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0));
            int type = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
            string body = Encoding.UTF8.GetString(data, 8, size - 10);

            return (id, type, body);
        }

        public void Dispose()
        {
            stream?.Dispose();
            client.Dispose();
        }
    }
}
