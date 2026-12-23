using Content.Shared._EinsteinEngines.Language;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.LanguageLessons;

/// <summary>Lets its owner ask anyone to teach them that person's language.</summary>
[RegisterComponent]
public sealed partial class WGLanguageLearnerComponent : Component
{
    [DataField]
    public WGLessonRules Rules = new();
}

/// <summary>The lesson this player asked for and has no answer to yet, whichever side they are on.</summary>
[RegisterComponent, Access(typeof(WGLanguageLessonSystem))]
public sealed partial class WGLessonRequestComponent : Component
{
    [ViewVariables]
    public EntityUid Pupil;

    [ViewVariables]
    public EntityUid Teacher;

    [ViewVariables]
    public ProtoId<LanguagePrototype> Language;

    [ViewVariables]
    public WGLessonRules Rules = new();
}

/// <summary>The lesson this pupil is in.</summary>
[RegisterComponent, Access(typeof(WGLanguageLessonSystem))]
public sealed partial class WGLessonComponent : Component
{
    [ViewVariables]
    public EntityUid Teacher;

    [ViewVariables]
    public ProtoId<LanguagePrototype> Language;

    [ViewVariables]
    public WGLessonRules Rules = new();

    /// <summary>Where the teacher stood when it began. Moving from there ends the lesson.</summary>
    [ViewVariables]
    public EntityCoordinates TeacherAt;
}

/// <summary>On a mind: the one language its player is learning this round, and how far they are. It follows them to a new body.</summary>
[RegisterComponent, Access(typeof(WGLanguageLessonSystem)), AutoGenerateComponentPause]
public sealed partial class WGLessonRecordComponent : Component
{
    [DataField]
    public ProtoId<LanguagePrototype>? Language;

    /// <summary>Lessons finished.</summary>
    [DataField]
    public int Lessons;

    /// <summary>Whether the last lesson is done and the language understood.</summary>
    [DataField]
    public bool Learned;

    /// <summary>When the next lesson can begin.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextLesson;
}
