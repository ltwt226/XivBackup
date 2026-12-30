namespace XivBackup.Tests;

internal static class Program
{
    [STAThread]
    static async Task<int> Main()
    {
        var tests = new (string Name, Func<Task> Run)[]
        {
            ("Restore path mapping rejects unsafe entries", CompareTests.MappingMapsPenumbraAndDalamudAndRejectsUnsafeOrDuplicateEntries),
            ("Mod manifest parser reads and rejects", CompareTests.ManifestParserReadsRenderedInventoryAndRejectsInvalid),
            ("Compare reports folder metadata and collection changes", CompareTests.CompareReportsAddedRemovedMetadataAndCollectionChanges),
            ("Rename pairing uses exact then possible matches", CompareTests.RenamesPairExactThenPossibleAndRejectAmbiguousOrSparse),
            ("Missing or malformed manifest keeps restore scope", CompareTests.MissingManifestOrMalformedManifestStillReturnsRestoreScope),
            ("Mapping errors keep mod diff but disable restore", CompareTests.MappingErrorsKeepModDiffButDisableRestore),
            ("Missing current folders warn and compare empty", CompareTests.MissingCurrentFoldersWarnAndCompareAgainstEmpty),
            ("Compare honors cancellation and encrypted archives", CompareTests.CompareHonorsCancellationAndOpensEncryptedArchive),
            ("Newer releases respect version boundaries", UpdateCheckerTests.NewerReleaseAndVersionBoundaries),
            ("Installer digest is parsed and normalized", UpdateCheckerTests.InstallerDigestIsParsedAndNormalized),
            ("Missing or malformed digest offers release only", UpdateCheckerTests.MissingOrMalformedDigestOffersReleaseOnly),
            ("Missing installer still offers release", UpdateCheckerTests.MissingInstallerStillOffersRelease),
            ("Invalid release and HTTP failures are reported", UpdateCheckerTests.InvalidReleaseAndHttpFailureAreErrors),
            ("Malformed installer asset is reported", UpdateCheckerTests.MalformedInstallerAssetIsAnError),
            ("Release request identifies the app", UpdateCheckerTests.RequestIdentifiesApp),
            ("Download completes and reports progress", UpdateCheckerTests.DownloadCompletesAndReportsProgress),
            ("Encryption header parses and rejects invalid values", EncryptionTests.HeaderRendersParsesAndRejectsInvalid),
            ("Encryption password policy and secret handling", EncryptionTests.PasswordPolicyAndSecret),
            ("Encrypted payload round trips at chunk boundaries", EncryptionTests.PayloadRoundTripsAtChunkBoundaries),
            ("Encryption password check distinguishes tampering", EncryptionTests.PasswordCheckDistinguishesWrongPasswordFromTampering),
            ("Encrypted payload supports Unicode and case-sensitive passwords", EncryptionTests.UnicodeAndCaseSensitivePasswords),
            ("Reader opens encrypted and unencrypted archives", EncryptionTests.ReaderOpensEncryptedAndUnencryptedArchives),
            ("Encrypted wrapper validation runs before password", EncryptionTests.WrapperValidationRunsBeforePassword),
            ("Verifier classifies encrypted outcomes", EncryptionTests.VerifierClassifiesEncryptedOutcomes),
            ("Decrypt to file verifies and cleans up", EncryptionTests.DecryptToFileVerifiesAndCleansUp),
            ("Encrypted writer layout and round trip", EncryptionTests.WriterEncryptedArchiveLayoutAndRoundTrip),
            ("Encrypted writer failure cleanup and collision", EncryptionTests.WriterEncryptedFailureCleanupAndCollision),
            ("Encrypted service logs without password", EncryptionTests.ServiceEncryptsAndLogsWithoutPassword),
            ("Service rejects mismatched encryption flags", EncryptionTests.ServiceRejectsMismatchedEncryptionFlags),
            ("Encryption preference defaults and round trips", EncryptionTests.EncryptionPreferenceDefaultsAndRoundTrips),
            ("Canceled download removes partial file", UpdateCheckerTests.CanceledDownloadRemovesPartialFile),
            ("Download failures preserve existing files", UpdateCheckerTests.DownloadFailuresPreserveExistingFiles),
            ("Download rejects digest mismatch", UpdateCheckerTests.DownloadRejectsDigestMismatch),
            ("Download without digest is rejected", UpdateCheckerTests.DownloadWithoutDigestIsRejected),
            ("Null and blank config paths use defaults", ConfigTests.NullAndBlankPathsUseDefaults),
            ("Invalid data dir is a usage error", ConfigTests.InvalidDataDirIsUsageError),
            ("Fresh config defaults to system", ConfigTests.FreshConfigDefaultsToSystem),
            ("Legacy config defaults to system", ConfigTests.LegacyConfigDefaultsToSystem),
            ("Invalid theme defaults to system", ConfigTests.InvalidThemeDefaultsToSystem),
            ("Normalization canonicalizes theme values", ConfigTests.NormalizeThemeCanonicalizesValues),
            ("Explicit saved theme stays explicit", ConfigTests.ExplicitSavedThemeStaysExplicit),
            ("Round trip preserves theme and paths", ConfigTests.RoundTripPreservesThemeAndPaths),
            ("System theme round trips through save", ConfigTests.SystemThemeRoundTripsThroughSave),
            ("Explicit preferences skip Windows probe", ThemeTests.ExplicitPreferencesSkipWindowsProbe),
            ("System follows Windows app theme", ThemeTests.SystemFollowsWindowsAppTheme),
            ("Unavailable Windows theme falls back to light", ThemeTests.UnavailableWindowsThemeFallsBackToLight),
            ("Toggling from resolved palette chooses opposite", ThemeTests.TogglingFromResolvedPaletteChoosesOpposite),
            ("Windows registry value interpretation", ThemeTests.WindowsRegistryValueInterpretation),
            ("Fresh and legacy zoom default to 100", ConfigTests.FreshAndLegacyZoomDefaultTo100),
            ("Zoom presets normalize values", ConfigTests.ZoomPresetsAndNormalization),
            ("Supported zoom presets round trip", ConfigTests.SupportedZoomRoundTripsThroughSave),
            ("Invalid saved zoom normalizes and preserves settings", ConfigTests.InvalidSavedZoomNormalizesAndPreservesOtherSettings),
            ("Schema-invalid zoom preserves other settings", ConfigTests.SchemaInvalidZoomPreservesOtherSettings),
            ("KeepLastBackups defaults, normalizes and round trips", ConfigTests.KeepLastBackupsDefaultsNormalizesAndRoundTrips),
            ("Unicode folders and orphans", InventoryTests.UnicodeFoldersAndOrphans),
            ("Invalid metadata remains listed", InventoryTests.InvalidMetadataIsAnEntryWarning),
            ("Inventory scans honor cancellation", InventoryTests.ScansHonorCancellation),
            ("Manifest preserves timestamp and nested arrays", RenderingTests.ManifestCompatibility),
            ("Manifest arrays and timestamps are culture independent", RenderingTests.ArrayShapesAndCulture),
            ("Report formatting is culture independent", RenderingTests.ReportFormattingIsCultureIndependent),
            ("Encrypted report and restore guide state encryption", RenderingTests.EncryptedReportAndRestoreGuide),
            ("Manifest HTML is escaped", RenderingTests.ManifestHtmlIsEscaped),
            ("JustBackup selects newest and honors override", DiscoveryTests.LatestAndOverride),
            ("JustBackup uses configured fallback without changing settings", DiscoveryTests.ConfiguredArchiveFallback),
            ("Blank launcher skips relative JustBackup settings", DiscoveryTests.BlankLauncherSkipsRelativeJustBackupSettings),
            ("Preflight creates output and rejects failures", DiscoveryTests.OutputPreflight),
            ("ZIP skips unopened optional files and reports actual entries", BackupTests.OptionalSource),
            ("ZIP aborts on midstream and verification failures", BackupTests.FailureCleanup),
            ("No usable payload fails without an archive", BackupTests.NoUsablePayload),
            ("ZIP preserves existing files and handles cancellation", BackupTests.CollisionAndCancellation),
            ("Backup service produces a usable archive", BackupTests.ServiceEndToEnd),
            ("Launch options resolve portable paths", ConfigTests.LaunchOptionsResolvePaths),
            ("Installed and portable data locations stay separate", ConfigTests.InstalledAndPortableDataLocations),
            ("Checksum manifest renders sorted and parses", BackupFormatTests.ManifestRendersSortedAndParses),
            ("Writer adds verified checksum manifest", BackupFormatTests.WriterAddsVerifiedChecksumManifest),
            ("Valid archive verifies against checksums", BackupVerifierTests.ValidArchiveVerifies),
            ("Manifest content mismatches fail verification", BackupVerifierTests.ManifestContentMismatchesFail),
            ("Invalid checksum manifests fail verification", BackupVerifierTests.InvalidManifestFails),
            ("Unreadable and duplicate archives fail verification", BackupVerifierTests.UnreadableAndDuplicateArchivesFail),
            ("Legacy archives use CRC verification", BackupVerifierTests.LegacyArchiveUsesCrcCheck),
            ("Verification honors cancellation", BackupVerifierTests.VerificationHonorsCancellation),
            ("Backup file names match and sort collisions", HistoryTests.BackupFileNamesMatchPatternAndSortCollisions),
            ("History scan reads reports and checksum state", HistoryTests.HistoryScanReadsReportsAndChecksumState),
            ("History scan marks encrypted archives", HistoryTests.HistoryScanMarksEncryptedArchives),
            ("History scan handles missing folder and cancellation", HistoryTests.HistoryScanMissingFolderIsEmptyAndCancellationThrows),
            ("Retention plan keeps newest and orders suffixes", HistoryTests.RetentionPlanKeepsNewestAndOrdersBySuffix),
            ("Retention protects current run from future-dated files", HistoryTests.RetentionProtectsCurrentRunWithFutureDatedFile),
            ("Retention prune reports delete failures", HistoryTests.RetentionPruneReportsDeleteFailure),
            ("Backup service prunes after success and logs", HistoryTests.BackupServicePrunesAfterSuccessAndLogs),
            ("Backup service does not prune on failure", HistoryTests.BackupServiceDoesNotPruneOnFailure),
            ("Backup service prune failure leaves backup and warns", HistoryTests.BackupServicePruneFailureLeavesBackupAndWarns),
            ("Archive matches the reference fixture", ArchiveFixtureTests.MatchesReferenceArchive),
            ("Report reflects written archive and collision filename", BackupTests.ReportUsesWrittenArchiveAndFilename),
            ("Midstream cancellation removes partial output", BackupTests.MidstreamCancellation),
            ("Collision during verification retries with the correct report name", BackupTests.CollisionDuringVerification),
            ("ZIP and log names are culture independent", BackupTests.ZipAndLogNamesAreCultureIndependent),
            ("Blank launcher avoids relative Dalamud config reads", BackupTests.BlankLauncherDoesNotReadRelativeDalamudConfig),
            ("Canceled run carries log path", BackupTests.CanceledRunCarriesLogPath),
            ("Invalid data failure returns result and log", BackupTests.InvalidDataFailureReturnsResultAndLog),
            ("Palette uses plum and neutral tokens", AppPresentationTests.PaletteUsesExpectedTokens),
            ("Palette meets contrast requirements", AppPresentationTests.PaletteMeetsContrast),
            ("Theme button outlines non-primary buttons at rest", AppPresentationTests.ThemeButtonNonPrimaryOutlinedAtRest),
            ("Option checkbox indents child under parent label", AppPresentationTests.OptionCheckBoxIndentedChildAlignsWithParentLabel),
            ("Orphaned entries connects to mod manifest", AppPresentationTests.MainFormConnectsOrphanedEntriesToModManifest),
            ("Main form uses the brand mark window icon", AppPresentationTests.MainFormUsesBrandMarkWindowIcon),
            ("UI fonts choose installed families with fallbacks", AppPresentationTests.UiFontsChooseInstalledFamiliesWithFallbacks),
            ("UI fonts scale with zoom", AppPresentationTests.UiFontsScaleWithZoom),
            ("Font point scale composes zoom with monitor DPI", AppPresentationTests.FontPointScaleComposesZoomWithMonitorDpi),
            ("Main form fonts include monitor DPI factor", AppPresentationTests.MainFormFontsIncludeMonitorDpiFactor),
            ("Layout metrics scale with zoom", AppPresentationTests.UiLayoutScalesWithZoom),
            ("Drawing scale follows DPI and zoom", AppPresentationTests.UiDrawingScaleFollowsDpiAndZoom),
            ("Main form uses normalized zoom", AppPresentationTests.MainFormUsesNormalizedZoomAndScale),
            ("Set zoom persists only zoom and leaves unsaved edits", AppPresentationTests.SetZoomPersistsOnlyZoomAndLeavesUnsavedEdits),
            ("Set zoom normalizes unsupported and handles current", AppPresentationTests.SetZoomNormalizesUnsupportedAndHandlesCurrent),
            ("Set zoom rescales handle layout and fonts", AppPresentationTests.SetZoomRescalesHandleLayoutAndFonts),
            ("View zoom menu lists presets and raises selection", AppPresentationTests.ViewZoomMenuListsPresetsAndRaisesSelection),
            ("View zoom menu applies palette and check state", AppPresentationTests.ViewZoomMenuAppliesPaletteAndReflectsCheckedState),
            ("Form view zoom button updates on selection", AppPresentationTests.FormShowsViewZoomButtonAndUpdatesOnSelection),
            ("Expanded log body follows height budget", AppPresentationTests.ExpandedLogBodyFollowsHeightBudget),
            ("Scaled layout metrics follow DPI", AppPresentationTests.ScaledLayoutMetricsFollowDpi),
            ("Bounded layout heights limit stretch", AppPresentationTests.BoundedLayoutHeightsLimitStretch),
            ("History layout uses slack above workspace minimum", AppPresentationTests.HistoryLayoutUsesSlackAboveWorkspaceMinimum),
            ("Form uses bounded content column", AppPresentationTests.FormUsesBoundedContentColumn),
            ("Form uses DPI auto scaling", AppPresentationTests.FormUsesDpiAutoScaling),
            ("Activity content clips to panel outline", AppPresentationTests.ActivityContentClipsToPanelOutline),
            ("Progress bar exposes accessible value", AppPresentationTests.ProgressBarExposesAccessibleValue),
            ("History list formats rows and accessible summary", AppPresentationTests.HistoryListFormatsRowsAndAccessibleSummary),
            ("History list formats encrypted entries", AppPresentationTests.HistoryListFormatsEncryptedEntries),
            ("History list selection and empty state", AppPresentationTests.HistoryListSelectionAndEmptyState),
            ("History row palette meets contrast", AppPresentationTests.HistoryRowPaletteMeetsContrast),
            ("History operation slot cancels and supersedes", AppPresentationTests.HistoryOperationSlotCancelsAndSupersedes),
            ("History mode switches header controls and layout", AppPresentationTests.HistoryModeSwitchesHeaderControlsAndLayout),
            ("Retention preference saves only KeepLastBackups", AppPresentationTests.RetentionPreferenceSavesOnlyKeepLastBackups),
            ("Extract report to temp writes report text", AppPresentationTests.ExtractReportToTempWritesReportText),
            ("History list hover hit testing", AppPresentationTests.HistoryListHoverHitTesting),
            ("Cancel verification restores previous status", AppPresentationTests.CancelVerificationRestoresPreviousStatus),
            ("History scan enables actions after completion", AppPresentationTests.HistoryScanEnablesActionsAfterCompletion),
            ("History refresh after output change uses new folder", AppPresentationTests.HistoryRefreshAfterOutputChangeUsesNewFolder),
            ("Main form encryption option reads and writes preference", AppPresentationTests.MainFormEncryptionOptionReadsAndSavesPreference),
            ("Password dialog validates, masks and themes inputs", AppPresentationTests.PasswordDialogValidatesAndMasks),
            ("Password dialog scales with zoom", AppPresentationTests.PasswordDialogScalesWithZoom),
            ("Encryption layout fits at zoom and minimum size", AppPresentationTests.EncryptionLayoutFitsAtZoomAndMinimumSize),
            ("History decrypt action follows encrypted selection", AppPresentationTests.HistoryDecryptEnablementFollowsSelection),
            ("Encrypted report extraction uses password", AppPresentationTests.EncryptedReportExtractionUsesPassword),
        };
        int failed = 0;
        foreach (var (name, run) in tests)
        {
            try { await run(); Console.WriteLine($"PASS {name}"); }
            catch (Exception ex) { failed++; Console.WriteLine($"FAIL {name}: {ex.Message}"); }
        }
        Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed");
        return failed == 0 && tests.Length > 0 ? 0 : 1;
    }
}

internal static class Assert
{
    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, got {actual}");
    }
    public static void True(bool value) { if (!value) throw new Exception("Expected true"); }
    public static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }
}
