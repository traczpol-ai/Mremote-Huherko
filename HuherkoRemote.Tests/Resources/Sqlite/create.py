"""Creates the databases of this folder, which have the tables and the state that versions with Microsoft.Data.Sqlite left.

All data is made up. Run it in this folder: python3 create.py
"""
import hashlib
import os
import shutil
import sqlite3

TIME = "2026-01-02T03:04:05.0000000Z"


def create(name, script, rows=(), rows_in_log=()):
    """The rows in rows_in_log are only in the write-ahead log, as after the program was ended by force."""
    for file in (name, name + "-wal", "work.db", "work.db-wal", "work.db-shm"):
        if os.path.exists(file):
            os.remove(file)
    connection = sqlite3.connect("work.db", isolation_level=None)
    connection.execute("PRAGMA journal_mode=WAL")
    connection.execute("PRAGMA wal_autocheckpoint=0")
    connection.executescript(script)
    for sql, values in rows:
        connection.execute(sql, values)
    connection.execute("PRAGMA wal_checkpoint(TRUNCATE)")
    for sql, values in rows_in_log:
        connection.execute(sql, values)
    shutil.copyfile("work.db", name)
    if rows_in_log:
        shutil.copyfile("work.db-wal", name + "-wal")
    connection.close()
    os.remove("work.db")


SETTING = "INSERT INTO settings (category, key, value, value_type, updated_at) VALUES (?, ?, ?, ?, ?)"
OPTION = "INSERT INTO options (key, value, category, description, option_type, created_at, modified_at) VALUES (?, ?, ?, ?, ?, ?, ?)"
create("earlier.settings.db", """
CREATE TABLE IF NOT EXISTS schema_info (
    version     INTEGER NOT NULL,
    applied_at  TEXT    NOT NULL DEFAULT (datetime('now')),
    description TEXT
);
CREATE TABLE IF NOT EXISTS settings (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    category    TEXT    NOT NULL,
    key         TEXT    NOT NULL,
    value       TEXT,
    value_type  TEXT    NOT NULL DEFAULT 'string',
    created_at  TEXT    NOT NULL DEFAULT (datetime('now')),
    updated_at  TEXT    NOT NULL DEFAULT (datetime('now')),
    UNIQUE(category, key)
);
CREATE INDEX IF NOT EXISTS idx_settings_category_key ON settings(category, key);
CREATE TABLE IF NOT EXISTS options (
    id          INTEGER PRIMARY KEY AUTOINCREMENT,
    key         TEXT    NOT NULL UNIQUE,
    value       TEXT,
    category    TEXT,
    description TEXT,
    option_type TEXT    NOT NULL DEFAULT 'string',
    created_at  TEXT    NOT NULL DEFAULT (datetime('now')),
    modified_at TEXT    NOT NULL DEFAULT (datetime('now'))
);
CREATE INDEX IF NOT EXISTS idx_options_key ON options(key);
CREATE INDEX IF NOT EXISTS idx_options_category ON options(category);
CREATE TABLE IF NOT EXISTS external_apps (
    id           TEXT PRIMARY KEY,
    display_name TEXT NOT NULL,
    file_name    TEXT,
    arguments    TEXT,
    options      TEXT,
    sort_order   INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS panel_layout (
    id       INTEGER PRIMARY KEY,
    xml      TEXT NOT NULL,
    saved_at TEXT NOT NULL DEFAULT (datetime('now'))
);
INSERT INTO schema_info (version, description) VALUES (1, 'Initial schema');
""", [
    (SETTING, ("General", "Language", "Zażółć gęślą jaźń 🔑", "string", TIME)),
    (SETTING, ("General", "Empty", "", "string", TIME)),
    (SETTING, ("General", "Missing", None, "string", TIME)),
    (OPTION, ("Theme", "vs2015Dark", "Appearance", None, "string", TIME, TIME)),
], [
    (SETTING, ("General", "LastChange", "42", "int", TIME)),
    (OPTION, ("Timeout", "20", None, "seconds", "int", TIME, TIME)),
])

salt = bytes(range(16))
ADMINISTRATOR = "00000000-0000-0000-0000-000000000001"
USER = "11111111-2222-3333-4444-555555555555"
PROFILE = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"
ADD_USER = "INSERT INTO users VALUES (?, ?, ?, ?, ?, ?)"


def password_hash(password):
    return hashlib.pbkdf2_hmac("sha256", password.encode("utf-16-le"), salt, 210000, 32)


create("earlier.profiles.db", """
CREATE TABLE IF NOT EXISTS users (
    id TEXT PRIMARY KEY,
    user_name TEXT NOT NULL COLLATE NOCASE UNIQUE,
    is_administrator INTEGER NOT NULL DEFAULT 0,
    password_salt BLOB,
    password_hash BLOB,
    password_iterations INTEGER
);
CREATE TABLE IF NOT EXISTS connection_profiles (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL COLLATE NOCASE,
    database_path TEXT NOT NULL COLLATE NOCASE UNIQUE,
    is_shared INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS profile_access (
    profile_id TEXT NOT NULL REFERENCES connection_profiles(id) ON DELETE CASCADE,
    user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    access_level INTEGER NOT NULL,
    load_on_startup INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (profile_id, user_id)
);
CREATE TABLE IF NOT EXISTS profile_preferences (
    profile_id TEXT NOT NULL REFERENCES connection_profiles(id) ON DELETE CASCADE,
    user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    load_on_startup INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (profile_id, user_id)
);
""", [
    (ADD_USER, (ADMINISTRATOR, "Admin", 1, salt, password_hash("synthetic admin"), 210000)),
    (ADD_USER, (USER, "Łukasz", 0, salt, password_hash("synthetic user"), 210000)),
    ("INSERT INTO connection_profiles VALUES (?, ?, ?, ?)", (PROFILE, "Serwery", "C:\\Synthetic\\connections.profile.db", 0)),
    ("INSERT INTO profile_access VALUES (?, ?, 4, 0)", (PROFILE, USER)),
    ("INSERT INTO profile_preferences VALUES (?, ?, 1)", (PROFILE, USER)),
])

# The value is the attribute Protected of confCons_v2_6.xml.
create("earlier.connections.db", """
CREATE TABLE IF NOT EXISTS connection_data (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    encrypted_data TEXT NOT NULL,
    cipher_engine TEXT NOT NULL,
    cipher_mode TEXT NOT NULL,
    kdf_iterations INTEGER NOT NULL,
    updated_at TEXT NOT NULL
);
""", [("INSERT INTO connection_data VALUES (1, ?, 'AES', 'GCM', 1000, ?)", (
    "8LmIO3+MWBY0zTmfjfOEdCGxhTAwnlohb1veTGNZFt6lAYvY2UOzWyjVzkx6V93smpbP0ZOuexN15u7rvwJEjawC", TIME))])
