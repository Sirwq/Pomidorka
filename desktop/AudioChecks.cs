sealed partial class TimerWindow
{
    // Use real decoders and the normal mixer path without opening an audio device.
    void CheckAudio()
    {
        if (!smoke) throw new InvalidOperationException();
        ImportAlarm(Asset("finish"));
        if (!File.Exists(AlarmPath) || File.ReadAllText(AlarmNamePath) != "finish.wav")
            throw new Exception("Missing imported signal");
        var bad = Path.Combine(profile, "broken.wav");
        File.WriteAllText(bad, "not audio");
        bool rejected = false;
        try { ImportAlarm(bad); }
        catch (Exception) { rejected = true; }
        File.Delete(bad);
        if (!rejected || File.ReadAllText(AlarmNamePath) != "finish.wav")
            throw new Exception("Invalid import changed the signal");
        PlayAtVolume();
        if (signal == null || signal.Gain.Volume != soundVolume / 100f || testChimes != 1)
            throw new Exception("Custom signal failed");
        testChimes = 0;
        HandleAudio("audio clear");
        if (signal != null || File.Exists(AlarmPath) || File.Exists(AlarmNamePath))
            throw new Exception("Default signal was not restored");

        HandleAudio("audio ambience rain 40");
        if (ambience != null) throw new Exception("Rain started while paused");
        SyncAmbience(true);
        var rain = ambience ?? throw new Exception("Missing rain");
        HandleAudio("audio ambience rain 25");
        SyncAmbience(true);
        if (rain != ambience || rain.Gain.Volume != .25f) throw new Exception("Rain restarted on adjustment");
        var buffer = new float[8192];
        using (var wav = new NAudio.Wave.WaveFileReader(Asset("rain"))) {
            long remaining = wav.SampleCount * wav.WaveFormat.Channels + 1;
            while (remaining > 0) {
                if (rain.Gain.Read(buffer, 0, buffer.Length) != buffer.Length) throw new Exception("Rain failed to loop");
                remaining -= buffer.Length;
            }
        }
        HandleAudio("audio ambience fire 40");
        if (ambience == null || ambience == rain) throw new Exception("Fire did not replace rain");
        SyncAmbience(false);
        if (ambience != null) throw new Exception("Ambience did not stop");
        HandleAudio("audio ambience off 40");
    }
}
