using System.Text.Json.Serialization;

namespace NeonSidekick.Skills;

/// <summary>
/// AOT-safe JSON context for the skills area's files, a sibling of <see cref="Speech.SpeechJsonContext"/>: the project skill trust list
/// (<see cref="ProjectSkillTrust"/>). The skill installer's types went with <c>/skills add</c> (2026-12-06). Reflection serialisation is off project-wide.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(List<ProjectTrustEntry>))]
internal sealed partial class SkillsJsonContext : JsonSerializerContext;
