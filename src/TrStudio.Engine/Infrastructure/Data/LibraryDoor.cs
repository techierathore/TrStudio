using System.Data;
using Microsoft.Data.Sqlite;

namespace TrStudio.Engine.Infrastructure.Data;

/// <summary>
/// Opens one of the library's files until the engine is closed, and never after (REQ-NFR-026). A task that still runs then gets an error and
/// makes no file, and no connection is kept open, so a copy of the library can take its place. A connection that is at work at that moment is
/// waited for shortly; SQLite puts the library into its one file when the last connection is closed.
/// </summary>
internal sealed class LibraryDoor : IDisposable
{
    private static readonly TimeSpan cMostWait = TimeSpan.FromMilliseconds(500);
    private readonly string objConnection;
    private readonly ReaderWriterLockSlim objLock = new();
    private bool blnClosed;
    private int intOut;

    /// <summary>Creates it; nothing is opened yet.</summary>
    /// <param name="aConnection">The connection string of the file.</param>
    public LibraryDoor(string aConnection) => objConnection = aConnection;

    /// <summary>Opens the file with the settings every connection of the library has.</summary>
    /// <returns>The open connection.</returns>
    /// <exception cref="ObjectDisposedException">The engine is closed.</exception>
    public SqliteConnection Open()
    {
        // SQLite opens in place, so the close waits only for an opening that has begun.
        objLock.EnterReadLock();
        try
        {
            ObjectDisposedException.ThrowIf(blnClosed, this);
            var vConnection = new SqliteConnection(objConnection);
            vConnection.StateChange += (_, aChange) =>
            {
                _ = aChange.CurrentState switch
                {
                    ConnectionState.Open => Interlocked.Increment(ref intOut),
                    ConnectionState.Closed => Interlocked.Decrement(ref intOut),
                    _ => 0,
                };
            };
            try
            {
                vConnection.Open();
                SqliteDapperSetup.PrepareConnection(vConnection);
                return vConnection;
            }
            catch
            {
                vConnection.Dispose();
                throw;
            }
        }
        finally
        {
            objLock.ExitReadLock();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        objLock.EnterWriteLock();
        try
        {
            if (blnClosed)
            {
                return;
            }

            blnClosed = true;
        }
        finally
        {
            objLock.ExitWriteLock();
        }

        // One that does not come back in time closes by itself when it does, because its pool is gone then.
        SpinWait.SpinUntil(() => Volatile.Read(ref intOut) == 0, cMostWait);
        using var vAny = new SqliteConnection(objConnection);
        SqliteConnection.ClearPool(vAny);
    }
}
