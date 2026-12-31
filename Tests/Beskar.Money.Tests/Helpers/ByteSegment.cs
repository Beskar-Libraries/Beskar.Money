using System.Buffers;

namespace Beskar.Money.Tests.Helpers;

public sealed class ByteSegment : ReadOnlySequenceSegment<byte>
{
   public ByteSegment(ReadOnlyMemory<byte> memory)
   {
      Memory = memory;
   }

   public ByteSegment Append(ReadOnlyMemory<byte> memory)
   {
      var next = new ByteSegment(memory)
      {
         RunningIndex = RunningIndex + Memory.Length
      };

      Next = next;
      return next;
   }

   public static ReadOnlySequence<byte> CreateSplit(byte[] payload, int splitIndex)
   {
      var first = new ByteSegment(payload.AsMemory(0, splitIndex));
      var last = first.Append(payload.AsMemory(splitIndex));
      return new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
   }
}
