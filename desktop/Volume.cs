using NAudio.Wave;

sealed partial class TimerWindow
{
    AudioTrack? signal, ambience;
    string backgroundSound = "off", playingSound = "off";
    int backgroundVolume = 40, signalVolume = 75;
    bool working;

    int soundVolume {
        get => signalVolume;
        set {
            signalVolume = value;
            if (signal != null) signal.Gain.Volume = value / 100f;
        }
    }

    string AlarmPath => Path.Combine(profile, "alarm.wav");
    string AlarmNamePath => Path.Combine(profile, "alarm-name.txt");
    string Asset(string name) => Path.Combine(folder, "assets", name + ".wav");

    void AudioMessage(string message)
    {
        if (!closed) web.CoreWebView2.PostWebMessageAsString("audio " + message);
    }

    void ReportAlarm()
    {
        var name = File.Exists(AlarmPath)
            ? File.Exists(AlarmNamePath) ? File.ReadAllText(AlarmNamePath) : "alarm.wav"
            : "";
        AudioMessage("name " + name);
    }

    void ImportAlarm(string path)
    {
        using var audio = new AudioTrack(path, importing: true);
        Directory.CreateDirectory(profile);
        var temporary = Path.Combine(profile, Guid.NewGuid() + ".wav");
        try {
            WaveFileWriter.CreateWaveFile16(temporary, audio);
            File.Move(temporary, AlarmPath, overwrite: true);
            File.WriteAllText(AlarmNamePath, Path.GetFileName(path));
        } finally {
            File.Delete(temporary);
        }
        signal?.Dispose();
        signal = null;
    }

    void ChooseAlarm()
    {
        if (closed) return;
        try {
            using var dialog = new OpenFileDialog {
                Title = "Выберите сигнал завершения",
                Filter = "Аудиофайлы (*.wav, *.mp3)|*.wav;*.mp3",
                RestoreDirectory = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK || closed) return;
            ImportAlarm(dialog.FileName);
            ReportAlarm();
        } catch (AudioImportException ex) {
            AudioMessage("error " + ex.Message);
        } catch (Exception) {
            // Different decoders throw different exceptions for malformed input.
            AudioMessage("error Не удалось загрузить звук. Выберите другой файл WAV или MP3.");
        }
    }

    void HandleAudio(string message)
    {
        try {
            switch (message) {
                // Yield the WebView2 callback before entering the dialog's modal loop.
                case "audio choose": BeginInvoke(ChooseAlarm); break;
                case "audio clear":
                    File.Delete(AlarmPath);
                    File.Delete(AlarmNamePath);
                    signal?.Dispose();
                    signal = null;
                    ReportAlarm();
                    break;
                case "audio info": ReportAlarm(); break;
                case "audio ambience off":
                    backgroundSound = "off";
                    SyncAmbience(working);
                    break;
                default:
                    if (message.Split(' ') is ["audio", "ambience", var name, var level] &&
                        name is "rain" or "fire" or "off" && int.TryParse(level, out int percent)) {
                        backgroundSound = name;
                        backgroundVolume = Math.Clamp(percent, 0, 100);
                        SyncAmbience(working);
                    }
                    break;
            }
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            AudioMessage("error Не удалось открыть настройки звука.");
        }
    }

    void PlayAtVolume()
    {
        signal?.Dispose();
        signal = null;
        if (soundVolume == 0) return;
        try {
            if (File.Exists(AlarmPath)) {
                try { signal = new AudioTrack(AlarmPath); }
                catch (Exception) { AudioMessage("error Не удалось открыть свой звук. Включён обычный звон."); }
            }
            signal ??= new AudioTrack(Asset("finish"));
            signal.Play(soundVolume, smoke, SignalError);
            if (smoke) testChimes++;
        } catch (Exception) {
            signal?.Dispose();
            if (smoke) throw;
            SignalError();
        }
    }

    void SignalError() => AudioMessage("error Не удалось воспроизвести сигнал.");
    void BackgroundError() => AudioMessage("error Не удалось включить фоновый звук.");

    void SyncAmbience(bool working)
    {
        this.working = working;
        var next = working && backgroundVolume > 0 ? backgroundSound : "off";
        if (next == playingSound) {
            if (ambience != null) ambience.Gain.Volume = backgroundVolume / 100f;
            return;
        }
        // Remember failed attempts too, so timer ticks don't reopen a broken device.
        playingSound = next;
        ambience?.Dispose();
        ambience = null;
        if (next == "off") return;
        try {
            ambience = new AudioTrack(Asset(next), loop: true);
            ambience.Play(backgroundVolume, smoke, BackgroundError);
        } catch (Exception) {
            ambience?.Dispose();
            ambience = null;
            if (smoke) throw;
            BackgroundError();
        }
    }

    void StopAudio()
    {
        SyncAmbience(false);
        signal?.Dispose();
        signal = null;
    }
}
