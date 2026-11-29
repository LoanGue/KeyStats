# Security policy

## Reporting a vulnerability

Vulnerabilities are reported privately through GitHub: **Security** tab of the repository,
then **Report a vulnerability** (https://github.com/LoanGue/KeyStats/security/advisories/new).
This is the only channel. A vulnerability never goes into a public issue or pull request.

A useful report gives the affected version or commit, the steps to reproduce, and what an
attacker gains. It never contains real typed text, window titles or a real passphrase.

## Supported versions

Only the latest commit on `main` receives fixes. There are no maintained release branches.

## Scope

KeyStats records keystrokes, so the following count as vulnerabilities:

- typed text, window titles or the private key reaching disk in clear (database, log,
  temporary file, exception message, crash dump written by KeyStats), except the key-by-key
  CSV export the user requests explicitly (see below);
- the agent being able to decrypt what it records, or the private key outliving the
  dashboard's lock or close;
- any network traffic or listening port, or a dependency loaded from the network;
- another non-administrator Windows account reading the data or driving the agent's named pipe;
- injected keystrokes being recorded at all;
- excluded applications or password fields being recorded beyond a key count.

## Out of scope

- The key-by-key CSV export ("Détail touche par touche" on the Réglages page) writes the typed
  keys in clear, by design. It is offered only while the dashboard is unlocked, after a warning
  the user accepts, and it streams straight into the folder picked in the system dialog, with no
  intermediate file. The exported file is the user's responsibility. A clear-text copy written
  anywhere else, or without the unlock and the accepted warning, stays in scope.

- A process running under the same Windows account, in any session, can read the data folder
  and open the agent's named pipe: the pipe is restricted to the current user and refuses
  remote clients (`PIPE_REJECT_REMOTE_CLIENTS`), but it is not restricted to the session,
  and the data folder keeps the default per-user permissions. Such a process reads the
  aggregated statistics, which are stored in clear, but not the encrypted text and titles.
- A dump of the dashboard process itself written by Windows Error Reporting can hold the
  passphrase or decrypted text (see "Vie privée" in the README).
- Changing the recovery passphrase does not rotate the master key. The replaced passphrase
  envelope is erased from the live database and from the backup mirror at its next run, but
  the old passphrase still opens any copy of `keystats.db` made before the change (manual
  copy, File History, cloud sync versions), the mirror until its next run, and a WAL journal
  whose truncating checkpoint was refused. After a passphrase leak, those copies have to be
  deleted by hand. A master key rotation is tracked in issue #389, planned after v1.

The design these guarantees rest on is described in the README ("Vie privée") and in
CLAUDE.md ("Règles impératives").
