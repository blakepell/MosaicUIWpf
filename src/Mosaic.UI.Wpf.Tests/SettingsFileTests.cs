/*
 * Mosaic UI for WPF
 *
 * @project lead      : Blake Pell
 * @website           : https://www.blakepell.com
 * @website           : https://www.apexgate.net
 * @copyright         : Copyright (c), 2023-2026 All rights reserved.
 * @license           : MIT - https://opensource.org/license/mit/
 */

using Argus.IO;
using Mosaic.UI.Wpf.Common;
using System.IO;
using Xunit;

namespace Mosaic.UI.Wpf.Tests
{
    public sealed class SettingsFileTests : IDisposable
    {
        private const string FileName = "AppSettings.json";
        private const string Good = """{"Name":"Saved"}""";
        private const string Backup = """{"Name":"Backup"}""";

        private readonly string _folder = Path.Combine(Path.GetTempPath(), $"MosaicSettingsFileTests-{Guid.NewGuid():N}");
        private readonly JsonFileService _fs;
        private readonly Func<SettingsReadFailure, SettingsRecoveryChoice> _prompt = SettingsFile.Prompt;

        private string SettingsPath => Path.Combine(_folder, FileName);

        private string BackupPath => SettingsPath + SettingsFile.BackupExtension;

        public SettingsFileTests()
        {
            _fs = new JsonFileService(_folder);
            SettingsFile.Prompt = _ => throw new InvalidOperationException("The user should not have been asked.");
        }

        public void Dispose()
        {
            SettingsFile.Prompt = _prompt;
            Directory.Delete(_folder, true);
        }

        [Fact]
        public void Load_ReturnsNullWithoutAsking_WhenThereAreNoFiles()
        {
            Assert.Null(SettingsFile.Load<TestSettings>(_fs, FileName));
        }

        [Theory]
        [InlineData("{\"Name\":\"Sa")]
        [InlineData("")]
        [InlineData("null")]
        public void Load_LeavesUnreadableFileAlone_WhenClosing(string contents)
        {
            File.WriteAllText(SettingsPath, contents);
            SettingsFile.Prompt = _ => SettingsRecoveryChoice.Close;

            Assert.Throws<SettingsNotLoadedException>(() => SettingsFile.Load<TestSettings>(_fs, FileName));

            Assert.Equal(contents, File.ReadAllText(SettingsPath));
            Assert.Single(Directory.GetFiles(_folder));
        }

        [Theory]
        [InlineData("{\"Name\":\"Sa")]
        [InlineData("")]
        [InlineData("null")]
        public void Load_KeepsBothFiles_WhenStartingFresh(string contents)
        {
            File.WriteAllText(SettingsPath, contents);
            File.WriteAllText(BackupPath, Backup);
            SettingsFile.Prompt = _ => SettingsRecoveryChoice.StartFresh;

            Assert.Null(SettingsFile.Load<TestSettings>(_fs, FileName));

            Assert.False(File.Exists(SettingsPath));
            Assert.Equal(contents, File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, FileName + ".kept-*"))));
            Assert.Equal(Backup, File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, FileName + ".bak.kept-*"))));
        }

        [Theory]
        [InlineData("{\"Name\":\"Sa")]
        [InlineData(null)]
        public void Load_RestoresBackup_WhenChosen(string? contents)
        {
            if (contents != null)
            {
                File.WriteAllText(SettingsPath, contents);
            }

            File.WriteAllText(BackupPath, Backup);
            SettingsFile.Prompt = failure =>
            {
                Assert.NotNull(failure.BackupDate);
                Assert.Equal(contents == null, failure.Error == null);
                return SettingsRecoveryChoice.UseBackup;
            };

            Assert.Equal("Backup", SettingsFile.Load<TestSettings>(_fs, FileName)?.Name);
            Assert.Equal(Backup, File.ReadAllText(SettingsPath));
            Assert.Equal(contents == null ? 0 : 1, Directory.GetFiles(_folder, FileName + ".kept-*").Length);
        }

        [Fact]
        public void Load_CanRetryLockedFile()
        {
            File.WriteAllText(SettingsPath, Good);
            var stream = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None);
            SettingsFile.Prompt = failure =>
            {
                Assert.True(failure.IsInaccessible);
                stream.Dispose();
                return SettingsRecoveryChoice.Retry;
            };

            Assert.Equal("Saved", SettingsFile.Load<TestSettings>(_fs, FileName)?.Name);
        }

        [Fact]
        public void Save_BacksUpFileThatWasLoaded()
        {
            File.WriteAllText(SettingsPath, Good);
            var settings = SettingsFile.Load<TestSettings>(_fs, FileName)!;
            settings.Name = "Changed";

            SettingsFile.Save(_fs, settings, FileName);

            Assert.Equal("Changed", _fs.Read<TestSettings>(FileName)?.Name);
            Assert.Equal(Good, File.ReadAllText(BackupPath));
            Assert.Equal(2, Directory.GetFiles(_folder).Length);
        }

        [Fact]
        public void Save_KeepsFileThatWasNeverLoaded()
        {
            File.WriteAllText(SettingsPath, Good);

            SettingsFile.Save(_fs, new TestSettings(), FileName);

            Assert.Equal(Good, File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, FileName + ".kept-*"))));
        }

        [Fact]
        public void Save_LeavesPreviousSettings_WhenFileCannotBeReplaced()
        {
            File.WriteAllText(SettingsPath, Good);
            var settings = SettingsFile.Load<TestSettings>(_fs, FileName)!;

            using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var ex = Record.Exception(() => SettingsFile.Save(_fs, settings, FileName));
                Assert.True(ex is IOException or UnauthorizedAccessException, ex?.ToString());
            }

            Assert.Equal(Good, File.ReadAllText(SettingsPath));
            Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
        }

        private sealed class TestSettings
        {
            public string? Name { get; set; }
        }
    }
}
