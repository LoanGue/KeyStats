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
  temporary file, exception message, crash dump written by KeyStats);
- the agent being able to decrypt what it records, or the private key outliving the
  dashboard's lock or close;
- any network traffic or listening port, or a dependency loaded from the network;
- another local user, or a process outside the current session, reading the data or
  driving the agent's named pipe;
- injected keystrokes, excluded applications or password fields being recorded beyond a
  key count.

The design these guarantees rest on is described in the README ("Vie privée") and in
CLAUDE.md ("Règles impératives").
