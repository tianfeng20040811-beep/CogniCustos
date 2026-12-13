using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// One way of turning speech into text. Two are planned: the Windows engine that ships with the
/// system, and a local ASR model once one is installed. Keeping them behind this interface means
/// the composer's microphone button never learns which one answered.
/// </summary>
public interface ISpeechRecognizer
{
    /// <summary>Stable id: "system", or "model:&lt;name&gt;".</summary>
    string Id { get; }

    /// <summary>Short name for the settings/status line.</summary>
    string Engine { get; }

    /// <summary>True when this recogniser can actually capture right now.</summary>
    bool IsAvailable { get; }

    /// <summary>What it is, or the concrete reason it cannot be used (never a generic "error").</summary>
    string Detail { get; }

    /// <summary>
    /// Capture one utterance and return the text. <paramref name="culture"/> is the interface
    /// language, so the recogniser can pick a matching acoustic model.
    /// </summary>
    Task<SpeechResult> ListenAsync(string culture, TimeSpan timeout, CancellationToken ct = default);

    /// <summary>Design 29, step 2: the language and the words for the next dictations. Most recognisers ignore it.</summary>
    void Configure(SpeechOptions options) { }

    /// <summary>
    /// User test 12-06 (#17): listen on, phrase after phrase (each handed to <paramref name="phrase"/>), until the student
    /// stops it or <paramref name="limits"/> say so. A recogniser that cannot listen on hears one utterance.
    /// </summary>
    async Task<DictationResult> DictateAsync(string culture, DictationLimits limits, Action<string> phrase, CancellationToken ct = default)
    {
        var once = await ListenAsync(culture, limits.NoSoundAtStart, ct).ConfigureAwait(false);
        if (once.Ok) { phrase(once.Text); return new DictationResult(DictationEnd.Silence) { HeardText = true }; }
        return ct.IsCancellationRequested ? new DictationResult(DictationEnd.UserStopped) : new DictationResult(DictationEnd.NoSound, once.Error);
    }
}

/// <summary>
/// Chooses between the installed recognisers: the local ASR model when the person asked for it
/// and it is installed, otherwise the system engine.
///
/// The model engine is deliberately a hole with a shape: an implementation exists, it reports
/// itself unavailable until a model is actually installed, and switching to it is a flag rather
/// than a rewrite.
/// </summary>
public sealed class VoiceInput
{
    private readonly ISpeechRecognizer _system;
    private readonly ISpeechRecognizer? _model;
    private bool _wantModel;

    public VoiceInput(ISpeechRecognizer system, ISpeechRecognizer? model = null, bool preferModel = false)
    {
        _system = system;
        _model = model;
        _wantModel = preferModel;
    }

    /// <summary>True when the person asked for the model engine and it can answer now.</summary>
    public bool PreferModel => _wantModel && _model is { IsAvailable: true };

    /// <summary>Design 29, R19: the local model was chosen (it may still be falling back).</summary>
    public bool WantsModel => _wantModel && _model is not null;

    /// <summary>R5 and R19: the model was chosen but Windows answers; why (T8 or T9), else null.</summary>
    public string? FallbackReason => WantsModel && !PreferModel ? _model!.Detail : null;

    /// <summary>The model recogniser, if this build has one.</summary>
    public ISpeechRecognizer? Model => _model;

    /// <summary>Design 29, step 2: passed to both recognisers.</summary>
    public void Configure(SpeechOptions options)
    {
        _system.Configure(options);
        _model?.Configure(options);
    }

    public IReadOnlyList<ISpeechRecognizer> Recognizers =>
        _model is null ? [_system] : [_system, _model];

    /// <summary>The recogniser that would answer, model first when it is both requested and installed.</summary>
    public ISpeechRecognizer Active =>
        PreferModel && _model is { IsAvailable: true } ? _model : _system;

    /// <summary>#17: the active recogniser listens on until stopped or the limits end it.</summary>
    public Task<DictationResult> DictateAsync(string culture, DictationLimits limits, Action<string> phrase, CancellationToken ct = default) =>
        Active.DictateAsync(culture, limits, phrase, ct);

    public SpeechInfo Status() =>
        new(Active.IsAvailable, Active.Id, Active.Detail);

    /// <summary>
    /// Ask for the model engine (or the system one). Returns the reason when the request cannot
    /// be honoured — switching to something that is not installed must say so, not fail later.
    /// </summary>
    public string? UseModel(bool useModel)
    {
        if (!useModel)
        {
            _wantModel = false;
            return null;
        }

        if (_model is null) return PromptLanguage.L("这个构建没有接入语音识别模型。", "This build has no speech recognition model attached.");
        _wantModel = true; // R19: the choice holds; Windows answers meanwhile and the row says why
        return _model.IsAvailable ? null : _model.Detail;
    }

    /// <summary>Capture one utterance with whichever recogniser is active.</summary>
    public Task<SpeechResult> ListenAsync(string culture, TimeSpan timeout, CancellationToken ct = default)
    {
        var active = Active;
        if (!active.IsAvailable) return Task.FromResult(SpeechResult.Fail(active.Detail, active.Id));

        return active.ListenAsync(culture, timeout, ct);
    }
}
