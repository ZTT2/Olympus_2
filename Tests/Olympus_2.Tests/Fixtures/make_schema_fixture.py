#!/usr/bin/env python3
"""
Writes the database schema of one Olympus commit as plain SQL (design OLY-19 §16.6): the CREATE TABLE and
CREATE INDEX statements found in the C# sources of that commit, followed by the ALTER TABLE ... ADD COLUMN
statements the managers apply to older databases, in source order. The result is what a database created by that
commit looks like. No data: the tests append the hand-written rows of fixture-data.sql.

    python3 make_schema_fixture.py <commit> <output.sql>

Run from anywhere inside the repository. The committed fixtures are frozen: regenerate one only on purpose, and
review the diff. Needs git and Python 3, nothing else.
"""
import re
import subprocess
import sys

CREATE = re.compile(r'CREATE TABLE IF NOT EXISTS \w+ \(.*?\);|CREATE (?:UNIQUE )?INDEX IF NOT EXISTS [^;"]+', re.S)
ENSURE_COLUMN = re.compile(r'EnsureColumn\(connection, "(\w+)", "(\w+)", "(\w+)"\)')
ADD_COLUMN = re.compile(r'"ALTER TABLE (\w+) ADD COLUMN ([^"{}]+?)"')
LOOP = re.compile(r'foreach \(var \(column, type\) in (new\[\]\s*\{.*?\}|\w+)\)\s*if \(!Db\.HasColumn\(connection, "(\w+)", column\)\)', re.S)
PAIR = re.compile(r'\("(\w+)",\s*"(\w+(?: [A-Z ]+\w*)?)"\)')


def git(*args):
    return subprocess.run(['git', *args], check=True, capture_output=True, text=True).stdout


def sources(commit):
    for path in git('ls-tree', '-r', '--name-only', commit).splitlines():
        if path.endswith('.cs') and not path.startswith(('Tests/', 'Olympus.SyncService/')):
            yield path, git('show', f'{commit}:{path}')


def main():
    commit, out = sys.argv[1], sys.argv[2]
    creates, alters, seen = [], [], set()
    for path, text in sources(commit):
        for m in CREATE.finditer(text):
            statement = re.sub(r'[ \t]+', ' ', m.group(0))
            if not statement.endswith(';'):
                statement += ';'
            if statement not in seen:
                seen.add(statement)
                creates.append((path, statement))
        for table, column, type_ in ENSURE_COLUMN.findall(text):
            alters.append((path, table, f'{column} {type_}'))
        for table, definition in ADD_COLUMN.findall(text):
            alters.append((path, table, definition.strip()))
        for m in LOOP.finditer(text):
            expression, table = m.group(1), m.group(2)
            if not expression.startswith('new'):
                named = re.search(re.escape(expression) + r'\s*=\s*\{(.*?)\};', text, re.S)
                expression = named.group(1) if named else ''
            for column, type_ in PAIR.findall(expression):
                alters.append((path, table, f'{column} {type_}'))

    with open(out, 'w', newline='\n') as f:
        f.write(f'-- Schema of Olympus commit {commit}, written by make_schema_fixture.py. Do not edit by hand.\n')
        for path, statement in sorted((c for c in creates if 'TABLE' in c[1][:20]), key=lambda c: (c[0], c[1])):
            f.write(f'\n-- {path}\n{statement}\n')
        f.write('\n-- Columns added by later versions (applied to older databases)\n')
        done = set()
        for path, table, definition in alters:
            key = (table, definition.split()[0])
            created = next((c[1] for c in creates if c[1].startswith(f'CREATE TABLE IF NOT EXISTS {table} ')), '')
            if key in done or re.search(r'\b' + key[1] + r'\b', created):
                continue   # already in the CREATE statement (the manager only adds it to databases made before)
            done.add(key)
            f.write(f'ALTER TABLE {table} ADD COLUMN {definition};\n')
        f.write('\n-- Indexes\n')
        for path, statement in sorted((c for c in creates if 'INDEX' in c[1][:30]), key=lambda c: c[1]):
            f.write(statement + '\n')


main()
