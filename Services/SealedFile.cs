using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DynamicIsland.Services;

/// <summary>
/// Own: a file closed with a password (AES-256-GCM, the key made of the password by PBKDF2-SHA256). It is written and read in pieces of a
/// megabyte, each with its number and whether it is the last under the same seal: nothing can be changed, swapped or cut off unnoticed.
/// Layout: "ATOLLP01", rounds (4), salt (16), nonce (8); then pieces: length with the top bit for the last (4), tag (16), what it holds.
/// </summary>
public static class SealedFile
{
    private static readonly byte[] Magic = "ATOLLP01"u8.ToArray();
    private const int HeadLength = 8 + 4 + 16 + 8, PieceLength = 1 << 20, Rounds = 600_000;

    /// <summary>The password doesn't fit, or (told apart only as far as that can be) the file was damaged.</summary>
    public sealed class WrongPassword : Exception;
    public sealed class Damaged(string how) : Exception(how);

    public static bool IsSealed(string file)
    {
        using var f = File.OpenRead(file);
        var head = new byte[Magic.Length];
        return f.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && head.AsSpan().SequenceEqual(Magic);
    }

    private static byte[] KeyOf(string password, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC)), salt, rounds, HashAlgorithmName.SHA256, 32);

    private static byte[] Nonce(byte[] head, uint number)
    {
        var n = new byte[12];
        head.AsSpan(HeadLength - 8, 8).CopyTo(n);
        BinaryPrimitives.WriteUInt32BigEndian(n.AsSpan(8), number);
        return n;
    }

    /// <summary>What goes with each piece under the seal: the head, its number, its length and whether it is the last.</summary>
    private static byte[] With(byte[] head, uint number, uint length)
    {
        var w = new byte[head.Length + 8];
        head.CopyTo(w, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(w.AsSpan(head.Length), number);
        BinaryPrimitives.WriteUInt32LittleEndian(w.AsSpan(head.Length + 4), length);
        return w;
    }

    /// <summary>What is written into this is sealed into the other; it must be disposed of, or the end is missing.</summary>
    public static Stream Write(Stream into, string password, int rounds = Rounds) => new Writer(into, password, rounds);

    private sealed class Writer : Stream
    {
        private readonly Stream _into;
        private readonly byte[] _head = new byte[HeadLength], _piece = new byte[PieceLength], _sealed = new byte[PieceLength];
        private readonly AesGcm _aes;
        private int _full;
        private uint _number;
        private bool _ended;

        public Writer(Stream into, string password, int rounds)
        {
            _into = into;
            Magic.CopyTo(_head, 0);
            BinaryPrimitives.WriteInt32LittleEndian(_head.AsSpan(8), rounds);
            RandomNumberGenerator.Fill(_head.AsSpan(12));   // the salt and the nonce
            _aes = new AesGcm(KeyOf(password, _head[12..28], rounds), 16);
            _into.Write(_head);
        }

        private void Put(bool last)
        {
            uint length = (uint)_full | (last ? 0x8000_0000u : 0);
            Span<byte> tag = stackalloc byte[16], said = stackalloc byte[4];
            _aes.Encrypt(Nonce(_head, _number), _piece.AsSpan(0, _full), _sealed.AsSpan(0, _full), tag, With(_head, _number, length));
            BinaryPrimitives.WriteUInt32LittleEndian(said, length);
            _into.Write(said); _into.Write(tag); _into.Write(_sealed.AsSpan(0, _full));
            _number++;
            _full = 0;
        }

        public override void Write(ReadOnlySpan<byte> what)
        {
            while (what.Length > 0)
            {
                if (_full == PieceLength) Put(last: false);
                int n = Math.Min(what.Length, PieceLength - _full);
                what[..n].CopyTo(_piece.AsSpan(_full));
                _full += n;
                what = what[n..];
            }
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_ended) { _ended = true; Put(last: true); _aes.Dispose(); _into.Flush(); }
            base.Dispose(disposing);
        }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>What such a file holds, opened, into this. Nothing that isn't as it was sealed gets there.</summary>
    public static void Open(Stream from, string password, Stream into)
    {
        var head = new byte[HeadLength];
        if (from.ReadAtLeast(head, HeadLength, throwOnEndOfStream: false) < HeadLength || !head.AsSpan(0, 8).SequenceEqual(Magic)) throw new Damaged("no head");
        int rounds = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(8));
        if (rounds is < 1000 or > 10_000_000) throw new Damaged("rounds");
        using var aes = new AesGcm(KeyOf(password, head[12..28], rounds), 16);
        byte[] said = new byte[4], tag = new byte[16], piece = new byte[PieceLength], plain = new byte[PieceLength];
        for (uint number = 0; ; number++)
        {
            if (from.ReadAtLeast(said, 4, throwOnEndOfStream: false) < 4) throw new Damaged("it ends too early");
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(said);
            bool last = (length & 0x8000_0000) != 0;
            int n = (int)(length & 0x7fff_ffff);
            if (n > PieceLength || from.ReadAtLeast(tag, 16, throwOnEndOfStream: false) < 16 || from.ReadAtLeast(piece.AsSpan(0, n), n, throwOnEndOfStream: false) < n) throw new Damaged("it ends too early");
            try { aes.Decrypt(Nonce(head, number), piece.AsSpan(0, n), tag, plain.AsSpan(0, n), With(head, number, length)); }
            catch (CryptographicException) { throw number == 0 ? new WrongPassword() : new Damaged("piece " + number); }
            into.Write(plain.AsSpan(0, n));
            if (last) return;
        }
    }
}
