using System;
using System.IO;
using AirGlance.App.Services;
using Xunit;

namespace AirGlance.App.Tests;

public sealed class CrashLoggerTests
{
    [Fact]
    public void Record_appends_the_exception_and_source()
    {
        var directory = Path.Combine(Path.GetTempPath(), "airglance-crash-" + Guid.NewGuid().ToString("N"));
        try
        {
            var entry = CrashLogger.Record(
                new InvalidOperationException("boom"),
                "dispatcher",
                DateTimeOffset.Parse("2026-12-07T10:00:00+08:00"),
                directory);

            var text = File.ReadAllText(Path.Combine(directory, CrashLogger.FileName));
            Assert.Contains("source=dispatcher", text);
            Assert.Contains("InvalidOperationException", text);
            Assert.Contains("boom", text);
            Assert.Equal(entry.TrimEnd(), text.TrimEnd());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Record_rotates_a_log_past_the_size_limit()
    {
        var directory = Path.Combine(Path.GetTempPath(), "airglance-crash-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, CrashLogger.FileName);
            File.WriteAllText(path, new string('x', (int)CrashLogger.MaxBytes + 1));

            CrashLogger.Record(new InvalidOperationException("later"), "task", directory: directory);

            Assert.True(File.Exists(Path.Combine(directory, "crash.1.log")));
            Assert.True(new FileInfo(path).Length < CrashLogger.MaxBytes);
            Assert.Contains("later", File.ReadAllText(path));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
