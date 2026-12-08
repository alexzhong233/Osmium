using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Osmium.Core.Network;

internal sealed class LanMediaOffer : IDisposable
{
    public const int Size = 34;
    public ushort Port { get; }
    public byte[] Key { get; }
    public byte[] AuthTag { get; }

    private LanMediaOffer(ushort port, byte[] key)
    {
        Port = port;
        Key = key;
        AuthTag = HMACSHA256.HashData(key, "Osmium LAN encrypted media v1"u8);
    }

    public static LanMediaOffer Create(ushort port) =>
        new(port, RandomNumberGenerator.GetBytes(32));

    public static LanMediaOffer Decode(byte[] data)
    {
        try
        {
            ushort port = BinaryPrimitives.ReadUInt16BigEndian(data);
            if (port == 0) throw new InvalidDataException();
            return new LanMediaOffer(port, data[2..Size]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
        }
    }

    public async Task SendAsync(LanChannel channel, CancellationToken cancellation)
    {
        var payload = new byte[Size];
        BinaryPrimitives.WriteUInt16BigEndian(payload, Port);
        Key.CopyTo(payload, 2);
        try
        {
            await channel.SendAsync(LanMessage.MediaOffer, payload, cancellation).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(Key);
        CryptographicOperations.ZeroMemory(AuthTag);
    }
}
