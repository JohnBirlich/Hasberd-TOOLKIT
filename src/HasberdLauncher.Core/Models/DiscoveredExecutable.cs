namespace HasberdLauncher.Core.Models;

/// <summary>
/// One executable option inside a discovered program folder (e.g. inside Package/, Installer/, or Portable/).
/// </summary>
public sealed record DiscoveredExeOption(
    string FileName,
    string RelativePath,
    string FullPath,
    string StorageFolder,
    ProgramType InferredType,
    long FileSizeBytes);

/// <summary>
/// Represents a single grouped application candidate found during a passive scan of ../Programs/.
/// Multiple EXEs inside the same Package/program directory are grouped here so the user picks the main EXE.
/// </summary>
public sealed record DiscoveredExecutable(
    string SuggestedName,
    string SuggestedDescription,
    string SuggestedCategory,
    string RelativePath,
    string FullPath,
    long FileSizeBytes,
    string SuggestedProfile = ProfileKeys.Shared,
    ProgramType SuggestedProgramType = ProgramType.Portable,
    string ProgramFolderRelativePath = "",
    IReadOnlyList<DiscoveredExeOption>? CandidateExecutables = null);
