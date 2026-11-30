using Microsoft.Data.Sqlite;

namespace KeyStats.Core.Storage;

/// <summary>Transactions en écriture et reprise après une annulation.</summary>
public sealed partial class KeyStatsDb
{
    // ---- Transactions ----

    /// <summary>
    /// Transaction en écriture (BEGIN IMMEDIATE), annulée si elle n'est pas validée. Différée, elle ne prend
    /// le verrou d'écriture qu'à la première écriture, et seulement sur la base écrite : une base attachée
    /// qui n'est que lue n'est pas verrouillée.
    /// </summary>
    public DbTransaction BeginTransaction(bool deferred = false)
    {
        if (_inTransaction) throw new InvalidOperationException("Transaction déjà ouverte.");
        if (IsFaulted) throw new InvalidOperationException("Annulation impossible lors de la dernière transaction : base à rouvrir.");
        Exec(deferred ? "BEGIN DEFERRED" : "BEGIN IMMEDIATE");
        _inTransaction = true;
        return new DbTransaction(this);
    }

    /// <summary>
    /// Reporte tout le journal WAL dans la base et le ramène à zéro octet. Faux si une lecture ou une
    /// écriture d'une autre connexion l'en a empêché au-delà du délai d'attente.
    /// </summary>
    public bool TruncateWal()
    {
        using var cmd = Command("PRAGMA wal_checkpoint(TRUNCATE)");
        using var r = cmd.ExecuteReader();
        return r.Read() && r.GetInt64(0) == 0;
    }

    /// <summary>
    /// Vrai après un vidage du journal refusé (<see cref="TruncateWalOrRetryLater"/>) et pas encore réussi :
    /// le journal peut encore garder des pages effacées. Retenté par <see cref="RetryWalTruncate"/> et à la
    /// fermeture de la connexion.
    /// </summary>
    public bool WalTruncatePending { get; private set; }

    /// <summary>Vidages refusés depuis l'ouverture, pour le diagnostic : un compteur, rien d'autre.</summary>
    public int WalTruncateRefusals { get; private set; }

    /// <summary>
    /// <see cref="TruncateWal"/> qui retient un refus : la fermeture de la connexion le retente, tant qu'une autre
    /// (l'agent) garde la base ouverte et que SQLite ne vide donc pas le journal de lui-même.
    /// </summary>
    public bool TruncateWalOrRetryLater()
    {
        bool done = TruncateWal();
        WalTruncatePending = !done;
        if (!done) WalTruncateRefusals++;
        return done;
    }

    /// <summary>
    /// Retente un vidage refusé plus tôt (<see cref="WalTruncatePending"/>), hors transaction ; sans effet sinon.
    /// Un nouveau refus reste en attente et compte dans <see cref="WalTruncateRefusals"/>, une base en erreur
    /// aussi, sans exception : l'appelant (verrouillage, sauvegarde) ne doit pas échouer pour autant.
    /// </summary>
    /// <returns>Vrai s'il ne reste plus de vidage en attente.</returns>
    public bool RetryWalTruncate()
    {
        if (!WalTruncatePending || _inTransaction) return !WalTruncatePending;
        try
        {
            return TruncateWalOrRetryLater();
        }
        catch (SqliteException)
        {
            WalTruncateRefusals++;
            return false;
        }
    }

    public sealed class DbTransaction : IDisposable
    {
        private KeyStatsDb? _db;

        internal DbTransaction(KeyStatsDb db) => _db = db;

        public void Commit()
        {
            var db = _db ?? throw new InvalidOperationException("Transaction terminée.");
            _db = null;
            db._inTransaction = false;
            try
            {
                db.Exec("COMMIT");
            }
            catch
            {
                db.RollbackQuietly();
                throw;
            }
        }

        public void Dispose()
        {
            if (_db is null) return;
            var db = _db;
            _db = null;
            db._inTransaction = false;
            db.RollbackQuietly();
        }
    }

    /// <summary>
    /// Vrai si un <c>ROLLBACK</c> a échoué et que la connexion est restée dans une transaction : l'état
    /// de la base est inconnu, toute nouvelle transaction est refusée. L'appelant ferme et rouvre la base.
    /// </summary>
    public bool IsFaulted { get; private set; }

    /// <summary>Tests : met la base dans l'état d'une annulation ratée, sans dépendre d'une panne de SQLite.</summary>
    internal void MarkFaultedForTests() => IsFaulted = true;

    /// <summary>Code d'erreur SQLite du dernier <c>ROLLBACK</c> en échec (0 sinon), pour le journal de diagnostic.</summary>
    public int LastRollbackErrorCode { get; private set; }

    /// <summary>
    /// Annule la transaction en cours si SQLite ne l'a pas déjà fait (SQLITE_FULL, IOERR, BUSY l'annulent
    /// d'office), sans masquer l'erreur d'origine. Les caches sont vidés dans tous les cas. Un échec de
    /// l'annulation est noté (<see cref="IsFaulted"/>, <see cref="LastRollbackErrorCode"/>) au lieu d'être levé.
    /// </summary>
    private void RollbackQuietly()
    {
        try
        {
            if (InTransactionNative) Exec("ROLLBACK");
        }
        catch (SqliteException e)
        {
            LastRollbackErrorCode = e.SqliteErrorCode;
            IsFaulted = InTransactionNative;
        }
        finally
        {
            OnRollback();
        }
    }

    private bool InTransactionNative => SQLitePCL.raw.sqlite3_get_autocommit(_conn.Handle) == 0;

    /// <summary>
    /// Les ids mis en cache pendant la transaction annulée n'existent plus, et les noms de produit écrits avec elle
    /// sont perdus : ils seront réécrits au prochain passage de l'appli.
    /// </summary>
    private void OnRollback()
    {
        RollbackCount++;
        _apps.Clear();
        _named.Clear();
        _layoutIds.Clear();
        _layouts.Clear();
    }
}
