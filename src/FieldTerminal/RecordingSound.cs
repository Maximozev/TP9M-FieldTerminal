using Comfort.Common;
using EFT;
using FieldTerminal.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTerminal;

/// <summary>Plays the game's story recordings out of the player's own game. Nothing of them is in this mod.</summary>
internal sealed class RecordingSound
{
    private AudioSource? _source;
    private AudioClip? _clip;

    /// <summary>How far it is, in seconds.</summary>
    public float Time => _source != null ? _source.time : 0f;
    public bool IsPlaying => _source != null && _source.isPlaying;

    /// <returns>How long it is and what is said in it. Null: this game does not have it.</returns>
    public (float Length, IReadOnlyList<SpokenLine> Lines)? Load(Recording what)
    {
        Destroy();
        _clip = CommonAssets.Scripts.Audio.AudioTapesCollection.GetAudioClip(what.Clip);
        if (_clip == null || _clip.length < 0.1f) return null;
        if (_clip.loadState == AudioDataLoadState.Unloaded) _clip.LoadAudioData();
        _source = new GameObject("FieldTerminal player").AddComponent<AudioSource>();
        (_source.playOnAwake, _source.loop, _source.spatialBlend, _source.clip) = (false, false, 0f, _clip);
        // The same way out as the game's own sounds that come from no place, so the game's volume counts for it.
        if (Singleton<BetterAudio>.Instance is { } audio && audio != null) _source.outputAudioMixerGroup = audio.VeryStandartMixerGroup;
        return (_clip.length, Lines(what));
    }

    /// <summary>In the language of the game. Without its text a recording is played all the same.</summary>
    private static IReadOnlyList<SpokenLine> Lines(Recording what)
    {
        try
        {
            // The game puts the lines of its tapes in here. Its TapeSubtitlesStorage is a leftover that nothing fills.
            if (EFT.SubtitlesStorage.Instance is not { } all || !all.TryGetSubtitleData(new EFT.MongoID(what.Tape), out Il2CppReferenceArray<EFT.AnimationSequencePlayer.SubtitleParams> said) || said == null)
            {
                Plugin.Logger.LogWarning($"The recording {what.Name} has no text: the game does not have its lines");
                return [];
            }
            var lines = new List<SpokenLine>();
            foreach (EFT.AnimationSequencePlayer.SubtitleParams one in said)
                if (one != null) lines.Add(SpokenLine.Read(one.Start, one.End, LocalizationExtensions.Localized(one.Key, EStringCase.None)));
            return lines;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The recording has no text: {e.Message}");
            return [];
        }
    }

    public void Play(float at, float volume)
    {
        if (_source == null || _clip == null) return;
        _source.volume = volume;
        _source.Play();
        _source.time = Mathf.Clamp(at, 0f, _clip.length - 0.01f);
    }

    public void SetVolume(float volume) { if (_source != null && _source.volume != volume) _source.volume = volume; }

    public void Stop() { if (_source != null) _source.Stop(); }

    public void Destroy()
    {
        if (_source != null) { _source.Stop(); UnityEngine.Object.Destroy(_source.gameObject); }
        (_source, _clip) = (null, null);
    }
}
