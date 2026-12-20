# Online Examination System

ITI SQL Server database project: a 15-table online examination database with
64 stored procedures (52 CRUD, 6 core in `dbo`, 6 reports in `Report`).

## Contents

- `docs/` — Database Dictionary (final, 20 December 2026).
- `Reports/` — six Report Builder reports (.rdl).
- `ERD.png` and `Relational-Schema.png` — entity-relationship diagram and relational schema.
- `database/backup/` — the database backup (`.bak`) is delivered separately with the project submission and is not stored in this public repository, because it contains the seeded student/instructor data.

## Business rules

- Pass mark is 60; corrective exams register only students who scored below
  60 in a Normal exam of the same course, and only once per course.
- Absence counts as grade 0, applied per exam after its window ends.
- Exam generation and branch/track registration are separate procedures.
