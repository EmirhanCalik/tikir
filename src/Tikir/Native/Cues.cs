using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text;

namespace Tikir.Native;

public enum Cue
{
    Start,
    Stop,
    Off,
    NextMacro,
}

/// <summary>Short sounds, so a change can be noticed while another program covers the screen.</summary>
public static class Cues
{
    private const int SampleRate = 44100;
    private const int NoteMs = 70;

    private static readonly Dictionary<Cue, SoundPlayer> Players = new();

    /// <summary>Plays without waiting. A new sound replaces the one that is playing. Call from one thread.</summary>
    public static void Play(Cue cue)
    {
        if (!Players.TryGetValue(cue, out var player))
        {
            player = new SoundPlayer(new MemoryStream(CreateWave(Notes(cue))));
            Players[cue] = player;
        }

        try
        {
            player.Play();
        }
        catch (InvalidOperationException)
        {
            // No sound is better than no macro.
        }
    }

    internal static int[] Notes(Cue cue) => cue switch
    {
        Cue.Start => [660, 880],
        Cue.Stop => [880, 660],
        Cue.Off => [440, 330, 330],
        _ => [740],
    };

    /// <summary>A mono 16-bit WAV file with one note after the other.</summary>
    internal static byte[] CreateWave(int[] notes)
    {
        const int samplesPerNote = SampleRate * NoteMs / 1000;
        const double volume = 0.18 * short.MaxValue;
        const double fade = 300; // samples, so the notes do not click
        var bytes = notes.Length * samplesPerNote * sizeof(short);

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        writer.Write("RIFF".ToCharArray());
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt ".ToCharArray());
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data".ToCharArray());
        writer.Write(bytes);
        foreach (var note in notes)
        {
            for (var i = 0; i < samplesPerNote; i++)
            {
                var edge = Math.Min(1, Math.Min(i, samplesPerNote - 1 - i) / fade);
                writer.Write((short)(volume * edge * Math.Sin(2 * Math.PI * note * i / SampleRate)));
            }
        }

        return stream.ToArray();
    }
}
