using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Saving and restoring object databases: neither may depend on the temp folder or crash on a busy database.</summary>
[Collection("SQL finalization")] // changes the process environment, so never beside other tests
public class SqlImageTests
{
    [Fact]
    public void ImagesRoundTripWithoutAUsableTempFolder()
    {
        string? tmp = Environment.GetEnvironmentVariable("TMP"), temp = Environment.GetEnvironmentVariable("TEMP");
        string missing = Path.Combine(AppContext.BaseDirectory, "no-such-folder-" + Guid.NewGuid().ToString("N"));
        try
        {
            Environment.SetEnvironmentVariable("TMP", missing);
            Environment.SetEnvironmentVariable("TEMP", missing);
            using var db = SqlDb.OpenMemory();
            db.Exec("CREATE TABLE t (x); INSERT INTO t VALUES (7);");
            using var back = SqlDb.OpenMemory();
            back.Load(db.Serialize());
            Assert.Equal(db.Serialize(), back.Serialize());
            back.Exec("INSERT INTO t VALUES (8);"); // restored databases stay writable
        }
        finally
        {
            Environment.SetEnvironmentVariable("TMP", tmp);
            Environment.SetEnvironmentVariable("TEMP", temp);
        }
    }

    [Fact]
    public void AnEmptyDatabaseRoundTrips()
    {
        using var db = SqlDb.OpenMemory();
        using var back = SqlDb.OpenMemory();
        back.Load(db.Serialize());
    }

    [Fact]
    public void LoadingIntoADatabaseInUseFailsInsteadOfCrashing()
    {
        using var db = SqlDb.OpenMemory();
        db.Exec("CREATE TABLE t (x);");
        using var busy = SqlDb.OpenMemory();
        busy.Exec("CREATE TABLE z (x); BEGIN; INSERT INTO z VALUES (1);");
        Assert.Throws<InvalidDataException>(() => busy.Load(db.Serialize()));
    }
}
