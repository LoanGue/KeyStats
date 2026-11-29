namespace KeyStats.Core.Storage;

/// <summary>
/// Version 4 du schéma : les tables par jour et <c>key_minute</c> prennent l'appli, la nature de session et le
/// clavier dans leur clé, pour que chaque page suive les filtres. Les lignes d'avant n'ont pas ces dimensions :
/// elles passent dans le paquet inconnu (appli 0, nature 0 = <c>SessionKind.None</c>, clavier 0), comptées dans
/// les totaux sans filtre, jusqu'au recalcul depuis le brut. <c>day_char</c> et <c>day_wordlen</c> gardent leur
/// nature, <c>key_minute</c> son clavier.
/// </summary>
internal static class SchemaV4
{
    internal const string Migration =
        """
        CREATE TABLE key_minute_v4 (
            ts_min    INTEGER NOT NULL,
            key       INTEGER NOT NULL,
            device_id INTEGER NOT NULL,
            presses   INTEGER NOT NULL,
            repeats   INTEGER NOT NULL,
            app_id    INTEGER NOT NULL DEFAULT 0,
            kind      INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (ts_min, app_id, kind, device_id, key)
        ) WITHOUT ROWID;
        INSERT INTO key_minute_v4(ts_min, key, device_id, presses, repeats)
            SELECT ts_min, key, device_id, presses, repeats FROM key_minute;
        DROP TABLE key_minute;
        ALTER TABLE key_minute_v4 RENAME TO key_minute;

        CREATE TABLE day_char_v4 (
            day       INTEGER NOT NULL,
            kind      INTEGER NOT NULL,
            ch        INTEGER NOT NULL,
            n         INTEGER NOT NULL,
            app_id    INTEGER NOT NULL DEFAULT 0,
            device_id INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (day, app_id, kind, device_id, ch)
        ) WITHOUT ROWID;
        INSERT INTO day_char_v4(day, kind, ch, n) SELECT day, kind, ch, n FROM day_char;
        DROP TABLE day_char;
        ALTER TABLE day_char_v4 RENAME TO day_char;

        CREATE TABLE day_bigram_v4 (
            day       INTEGER NOT NULL,
            a         INTEGER NOT NULL,
            b         INTEGER NOT NULL,
            n         INTEGER NOT NULL,
            errors    INTEGER NOT NULL,
            lat       BLOB,                     -- HistogramCodec, échelle LogScale.BigramLatency
            app_id    INTEGER NOT NULL DEFAULT 0,
            kind      INTEGER NOT NULL DEFAULT 0,
            device_id INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (day, app_id, kind, device_id, a, b)
        ) WITHOUT ROWID;
        INSERT INTO day_bigram_v4(day, a, b, n, errors, lat) SELECT day, a, b, n, errors, lat FROM day_bigram;
        DROP TABLE day_bigram;
        ALTER TABLE day_bigram_v4 RENAME TO day_bigram;

        CREATE TABLE day_wordlen_v4 (
            day       INTEGER NOT NULL,
            kind      INTEGER NOT NULL,
            len       INTEGER NOT NULL,
            n         INTEGER NOT NULL,
            app_id    INTEGER NOT NULL DEFAULT 0,
            device_id INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (day, app_id, kind, device_id, len)
        ) WITHOUT ROWID;
        INSERT INTO day_wordlen_v4(day, kind, len, n) SELECT day, kind, len, n FROM day_wordlen;
        DROP TABLE day_wordlen;
        ALTER TABLE day_wordlen_v4 RENAME TO day_wordlen;

        CREATE TABLE day_shortcut_v4 (
            day       INTEGER NOT NULL,
            mods      INTEGER NOT NULL,
            key       INTEGER NOT NULL,
            n         INTEGER NOT NULL,
            app_id    INTEGER NOT NULL DEFAULT 0,
            kind      INTEGER NOT NULL DEFAULT 0,
            device_id INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (day, app_id, kind, device_id, mods, key)
        ) WITHOUT ROWID;
        INSERT INTO day_shortcut_v4(day, mods, key, n) SELECT day, mods, key, n FROM day_shortcut;
        DROP TABLE day_shortcut;
        ALTER TABLE day_shortcut_v4 RENAME TO day_shortcut;

        CREATE TABLE day_error_pair_v4 (
            day       INTEGER NOT NULL,
            typed     INTEGER NOT NULL,
            wanted    INTEGER NOT NULL,
            type      INTEGER NOT NULL,
            n         INTEGER NOT NULL,
            app_id    INTEGER NOT NULL DEFAULT 0,
            kind      INTEGER NOT NULL DEFAULT 0,
            device_id INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (day, app_id, kind, device_id, typed, wanted, type)
        ) WITHOUT ROWID;
        INSERT INTO day_error_pair_v4(day, typed, wanted, type, n) SELECT day, typed, wanted, type, n FROM day_error_pair;
        DROP TABLE day_error_pair;
        ALTER TABLE day_error_pair_v4 RENAME TO day_error_pair;

        CREATE TABLE day_metric_v4 (
            day       INTEGER NOT NULL,
            metric    INTEGER NOT NULL,
            value     INTEGER NOT NULL,
            app_id    INTEGER NOT NULL DEFAULT 0,
            kind      INTEGER NOT NULL DEFAULT 0,
            device_id INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (day, app_id, kind, device_id, metric)
        ) WITHOUT ROWID;
        INSERT INTO day_metric_v4(day, metric, value) SELECT day, metric, value FROM day_metric;
        DROP TABLE day_metric;
        ALTER TABLE day_metric_v4 RENAME TO day_metric;

        CREATE TABLE day_hist_v4 (
            day       INTEGER NOT NULL,
            hist      INTEGER NOT NULL,
            sub       INTEGER NOT NULL,
            data      BLOB NOT NULL,
            app_id    INTEGER NOT NULL DEFAULT 0,
            kind      INTEGER NOT NULL DEFAULT 0,
            device_id INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (day, app_id, kind, device_id, hist, sub)
        ) WITHOUT ROWID;
        INSERT INTO day_hist_v4(day, hist, sub, data) SELECT day, hist, sub, data FROM day_hist;
        DROP TABLE day_hist;
        ALTER TABLE day_hist_v4 RENAME TO day_hist;
        """;
}
