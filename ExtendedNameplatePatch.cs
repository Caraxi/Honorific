using System;
using Dalamud;
using Dalamud.Utility.Signatures;

namespace Honorific;

public class ExtendedNameplatePatch : IDisposable  {
    [Signature("4C 8B DC 41 56 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 49 8B 40")]
    private nint onRequestedUpdateAddress = 0;

    [Signature("48 8D 0D ?? ?? ?? ?? 4C 8B CF 48 89 44 24", ScanType = ScanType.StaticAddress)]
    private nint bufferAddress = 0;

    [Signature("48 8D 1D ?? ?? ?? ?? 48 C7 44 24 ?? 00 00 00 00 48 8B D3", ScanType = ScanType.StaticAddress, Offset = 3)]
    private nint newBufferAddress = 0;
    
    private readonly byte[] functionBoundary = [0xCC, 0xCC, 0xCC, 0xCC, 0xCC];
    private readonly byte[] originalBufferSize = [0xBA, 0x00, 0x02, 0x00, 0x00]; // 512
    private readonly byte[] largerBufferSize = [0xBA, 0x00, 0x08, 0x00, 0x00]; // 2048

    private void ApplyPatch(IntPtr functionAddress, IntPtr oldAddress, IntPtr newAddress, byte[] oldBufferSize, byte[] newBufferSize) {
        PluginService.Log.Debug($"Patching relative references in function {functionAddress:X} from {oldAddress:X} to {newAddress:X}");
        for (var i = 0; i <= 0x4000; i++) {
            var currentAddress = functionAddress + i;
            var nextInstructionAddress = currentAddress + sizeof(int);
            var relativeAddress = oldAddress - (long)nextInstructionAddress;
            if (relativeAddress is < int.MinValue or > int.MaxValue) continue;
            if (!SafeMemory.ReadBytes(currentAddress, functionBoundary.Length, out var bytes)) continue;
            
            if (bytes.SequenceEqual(functionBoundary)) {
                PluginService.Log.Debug($"Function boundary reached: {i:X}");
                break;
            }

            if (bytes.SequenceEqual(oldBufferSize)) {
                PluginService.Log.Debug($"Patching buffer size @ {currentAddress:X} => {BitConverter.ToUInt32(newBufferSize, 1)}");
                SafeMemory.WriteBytes(currentAddress, newBufferSize);
                i += 4;
                continue;
            }
            
            var existingRelativeAddress = BitConverter.ToInt32(bytes, 0);
            if (existingRelativeAddress != (int)relativeAddress) continue;
            var newRelativeAddress = newAddress - (long)nextInstructionAddress;
            if (newRelativeAddress is < int.MinValue or > int.MaxValue) {
                PluginService.Log.Error("Relative offset is too large");
                i += 3;
                continue;
            }

            PluginService.Log.Debug($"Patching buffer address @ {currentAddress:X} => {newAddress:X}");
            SafeMemory.WriteBytes(currentAddress, BitConverter.GetBytes((int)newRelativeAddress));
            i += 3;
        }
    }

    public ExtendedNameplatePatch() {
        PluginService.HookProvider.InitializeFromAttributes(this);
    }

    public void Apply() {
        if (onRequestedUpdateAddress == 0) return;
        if (bufferAddress == 0) return;
        if (newBufferAddress == 0) return;
        ApplyPatch(onRequestedUpdateAddress, bufferAddress, newBufferAddress, originalBufferSize, largerBufferSize);
    }

    public void Dispose() {
        if (onRequestedUpdateAddress == 0) return;
        if (bufferAddress == 0) return;
        if (newBufferAddress == 0) return;
        ApplyPatch(onRequestedUpdateAddress, newBufferAddress, bufferAddress, largerBufferSize, originalBufferSize);
    }
}
