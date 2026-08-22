using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VideoKontrolcu.Core;

public enum VolumeScope
{
    /// <summary>Ses degisikligi oynatici uygulamaya uygulandi.</summary>
    Player,
    /// <summary>Ses degisikligi sistem ana seviyesine uygulandi.</summary>
    System,
    /// <summary>Hem oynaticiya hem sisteme uygulandi.</summary>
    Both,
    /// <summary>Uygulanamadi.</summary>
    None
}

public readonly record struct VolumeResult(VolumeScope Scope, int Percent, bool Muted)
{
    public bool Success => Scope != VolumeScope.None;
}

/// <summary>
/// Ses kontrolu. Seviye Core Audio uzerinden yazilir (ozel adim yuzdesi korunur).
/// Sistem sesi degisince istege bagli olarak Windows'un yerlesik gostergesi acilir.
/// </summary>
public sealed class AudioController
{
    private static Guid _eventContext = Guid.NewGuid();
    private static readonly Guid IID_IAudioSessionManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
    private static readonly Guid IID_IAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
    private const uint CLSCTX_ALL = 0x17;

    /// <summary>Sesi verilen yuzde kadar degistirir. delta pozitif = artir.</summary>
    public VolumeResult AdjustVolume(
        uint processId, int deltaPercent, VolumeTargetMode target,
        bool showSystemOsd, double osdSeconds)
    {
        if (target == VolumeTargetMode.Both)
        {
            var playerPart = processId != 0
                ? AdjustPlayerVolume(processId, deltaPercent)
                : new VolumeResult(VolumeScope.None, 0, false);
            var systemPart = AdjustSystemVolume(deltaPercent, showSystemOsd, osdSeconds);

            if (playerPart.Success && systemPart.Success)
                return systemPart with { Scope = VolumeScope.Both };
            return systemPart.Success ? systemPart : playerPart;
        }

        if (target == VolumeTargetMode.Player && processId != 0)
        {
            var result = AdjustPlayerVolume(processId, deltaPercent);
            if (result.Success) return result;
            // Oynaticinin ses oturumu bulunamadiysa sistem sesine dus.
        }
        return AdjustSystemVolume(deltaPercent, showSystemOsd, osdSeconds);
    }

    public VolumeResult ToggleMute(
        uint processId, VolumeTargetMode target, bool showSystemOsd, double osdSeconds)
    {
        if (target == VolumeTargetMode.Both)
        {
            // Iki tarafi ayri ayri "toggle" etmek durumlarini birbirinden ayirir
            // (biri sessiz, digeri acik kalir). Once oynaticiyi cevirip sistemi
            // ayni degere zorluyoruz.
            var playerPart = processId != 0
                ? TogglePlayerMute(processId)
                : new VolumeResult(VolumeScope.None, 0, false);

            if (playerPart.Success)
            {
                SetSystemMute(playerPart.Muted, showSystemOsd, osdSeconds);
                return playerPart with { Scope = VolumeScope.Both };
            }
            return ToggleSystemMute(showSystemOsd, osdSeconds);
        }

        if (target == VolumeTargetMode.Player && processId != 0)
        {
            var result = TogglePlayerMute(processId);
            if (result.Success) return result;
        }
        return ToggleSystemMute(showSystemOsd, osdSeconds);
    }

    // ---------------------------------------------------------------- oynatici

    private VolumeResult AdjustPlayerVolume(uint processId, int deltaPercent)
    {
        return WithPlayerVolume(processId, volume =>
        {
            volume.GetMasterVolume(out float current);
            float next = Math.Clamp(current + deltaPercent / 100f, 0f, 1f);
            volume.SetMasterVolume(next, ref _eventContext);
            if (deltaPercent > 0)
            {
                volume.GetMute(out bool muted);
                if (muted) volume.SetMute(false, ref _eventContext);
            }
            volume.GetMute(out bool isMuted);
            return new VolumeResult(VolumeScope.Player, (int)Math.Round(next * 100), isMuted);
        });
    }

    private VolumeResult TogglePlayerMute(uint processId)
    {
        return WithPlayerVolume(processId, volume =>
        {
            volume.GetMute(out bool muted);
            volume.SetMute(!muted, ref _eventContext);
            volume.GetMasterVolume(out float current);
            return new VolumeResult(VolumeScope.Player, (int)Math.Round(current * 100), !muted);
        });
    }

    private VolumeResult WithPlayerVolume(uint processId, Func<ISimpleAudioVolume, VolumeResult> action)
    {
        IMMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out IMMDevice device);

            var iid = IID_IAudioSessionManager2;
            device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object managerObj);
            var manager = (IAudioSessionManager2)managerObj;

            manager.GetSessionEnumerator(out IAudioSessionEnumerator sessions);
            sessions.GetCount(out int count);

            for (int i = 0; i < count; i++)
            {
                sessions.GetSession(i, out IAudioSessionControl control);
                try
                {
                    if (control is not IAudioSessionControl2 control2) continue;

                    control2.GetState(out AudioSessionState state);
                    if (state == AudioSessionState.Expired) continue;

                    control2.GetProcessId(out uint sessionPid);
                    if (sessionPid != processId) continue;

                    if (control2 is ISimpleAudioVolume volume)
                        return action(volume);
                }
                finally
                {
                    if (control is not null && Marshal.IsComObject(control))
                        Marshal.ReleaseComObject(control);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("Oynatici sesi ayarlanamadi: " + ex.Message);
        }
        finally
        {
            if (enumerator is not null && Marshal.IsComObject(enumerator))
                Marshal.ReleaseComObject(enumerator);
        }

        return new VolumeResult(VolumeScope.None, 0, false);
    }

    // ------------------------------------------------------------------ sistem

    private VolumeResult AdjustSystemVolume(int deltaPercent, bool showOsd, double osdSeconds)
    {
        return WithEndpointVolume(endpoint =>
        {
            endpoint.GetMasterVolumeLevelScalar(out float current);
            float next = Math.Clamp(current + deltaPercent / 100f, 0f, 1f);
            endpoint.SetMasterVolumeLevelScalar(next, ref _eventContext);
            if (deltaPercent > 0)
            {
                endpoint.GetMute(out bool muted);
                if (muted) endpoint.SetMute(false, ref _eventContext);
            }
            endpoint.GetMute(out bool isMuted);

            if (showOsd)
            {
                RevealAndRestore(
                    endpoint, next, isMuted,
                    deltaPercent >= 0 ? VolumeOsd.Kind.Up : VolumeOsd.Kind.Down,
                    osdSeconds);
            }

            return new VolumeResult(VolumeScope.System, (int)Math.Round(next * 100), isMuted);
        });
    }

    private VolumeResult SetSystemMute(bool muted, bool showOsd, double osdSeconds)
    {
        return WithEndpointVolume(endpoint =>
        {
            endpoint.SetMute(muted, ref _eventContext);
            endpoint.GetMasterVolumeLevelScalar(out float current);
            if (showOsd)
                RevealAndRestore(endpoint, current, muted, VolumeOsd.Kind.Mute, osdSeconds);
            return new VolumeResult(VolumeScope.System, (int)Math.Round(current * 100), muted);
        });
    }

    private VolumeResult ToggleSystemMute(bool showOsd, double osdSeconds)
    {
        return WithEndpointVolume(endpoint =>
        {
            endpoint.GetMute(out bool muted);
            bool nextMuted = !muted;
            endpoint.SetMute(nextMuted, ref _eventContext);
            endpoint.GetMasterVolumeLevelScalar(out float current);
            if (showOsd)
                RevealAndRestore(endpoint, current, nextMuted, VolumeOsd.Kind.Mute, osdSeconds);
            return new VolumeResult(VolumeScope.System, (int)Math.Round(current * 100), nextMuted);
        });
    }

    /// <summary>
    /// Windows'un kendi gostergesini acar; kabugun kaydirdigi ~%2'yi hemen geri alir.
    /// Geri yazma, pencere aranmadan once ve kisa bir sure tekrarlanir ki gosterge
    /// ara degeri (or. 18) boyamasin.
    /// </summary>
    private static void RevealAndRestore(
        IAudioEndpointVolume endpoint, float level, bool muted, VolumeOsd.Kind kind, double osdSeconds)
    {
        try
        {
            VolumeOsd.Show(kind, osdSeconds);
        }
        catch (Exception ex)
        {
            Log.Write("Ses gostergesi acilamadi: " + ex.Message);
        }

        var sw = Stopwatch.StartNew();
        do
        {
            endpoint.SetMasterVolumeLevelScalar(level, ref _eventContext);
            endpoint.SetMute(muted, ref _eventContext);
            if (sw.ElapsedMilliseconds >= 120) break;
            Thread.Sleep(4);
        } while (true);
    }

    private VolumeResult WithEndpointVolume(Func<IAudioEndpointVolume, VolumeResult> action)
    {
        IMMDeviceEnumerator? enumerator = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out IMMDevice device);

            var iid = IID_IAudioEndpointVolume;
            device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out object endpointObj);
            var endpoint = (IAudioEndpointVolume)endpointObj;

            return action(endpoint);
        }
        catch (Exception ex)
        {
            Log.Write("Sistem sesi ayarlanamadi: " + ex.Message);
            return new VolumeResult(VolumeScope.None, 0, false);
        }
        finally
        {
            if (enumerator is not null && Marshal.IsComObject(enumerator))
                Marshal.ReleaseComObject(enumerator);
        }
    }
}
