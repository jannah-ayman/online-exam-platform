# Online Examination System

The database behind an online examination system for the **Information
Technology Institute (ITI)**, built as a SQL Server database project.
It serves three roles — admin, instructor and student — and every
operation, from generating an exam to correcting it, runs through
stored procedures. This repository contains the database itself:
the backup, the documentation and the reports.

- **Database:** SQL Server — 15 tables, 64 stored procedures
  (52 CRUD, 6 core procedures in `dbo`, 6 reports in `Report`)
- **Reports:** six Report Builder reports (`.rdl`)
- **Seeded data:** 600 students, 505 questions, 40 exams

---

## Business rules

- **Pass mark is 60.** Corrective exams register only students who scored
  below 60 in a Normal exam of the same course, and only once per course.
- **Absence counts as grade 0**, applied per exam after its window ends.
  Until then the grade stays `NULL` — "no result yet" is never confused
  with a real zero.
- **Corrective registration is rejected while any Normal grade is still
  `NULL`**, so the Normal exam must be closed first and absent students
  are never missed.
- **Exam generation and registration are separate steps.** An exam belongs
  to a course, not a branch; registration decides who actually sits it.
  The same exam can serve several branches, or a separate exam can be
  generated per branch with its own window and questions.
- **Grades are percentages (0–100)**, so results are comparable across
  exams with different total points.
- **Submission is final.** Answers, submit time and correction happen in
  one transaction; a second submission is rejected.

---

## Design decisions

- Every instructor and student belongs to one **(branch, track) pair**,
  enforced by a composite foreign key to `BRANCH_TRACK`.
- `INSTRUCTOR_COURSE` is a ternary relationship
  (branch, course, track) with one instructor per combination.
- `CHOICE` is a weak entity with the key `(QuestionID, ChoiceNo)`, and a
  filtered unique index guarantees at most one correct choice per question.
- `STUDENT_ANSWERS` uses overlapping composite foreign keys, so the
  database itself guarantees that the question belongs to the exam and the
  choice belongs to the question.
- Exam points are **derived** from its questions, never stored, so they
  can never disagree with the question bank.
- All foreign keys are `NO ACTION`: history is never deleted by accident.

---

## Contents

- `docs/database-dictionary.pdf` — Database Dictionary (updated
  25 December 2026), 13 pages: every table, column, constraint and
  business rule.
- `docs/ERD.png` and `docs/Relational-Schema.png` — entity-relationship
  diagram and relational schema.
- `Reports/` — six Report Builder reports: students by department,
  student grades, instructor courses, course topics, printable exam
  paper, and student answers against the model answer.
- `database/backup/` — final database backup
  (`online-examination-system.bak`, 25 December 2026).

## Core procedures

| Procedure | What it does |
|---|---|
| `SP_ExamGeneration` | Creates an exam with random questions from the course bank |
| `SP_ExamRegisterBranchTrack` | Registers an eligible branch/track cohort |
| `SP_ExamStart` | Checks registration and window, stamps the start time |
| `SP_ExamAnswers` | Submits answers and triggers correction, one transaction |
| `SP_ExamCorrection` | Calculates the percentage grade |
| `SP_CloseUnsubmittedExams` | Closes an exam; absent students receive 0 |

## Getting started

You need SQL Server 2025 and SQL Server Management Studio (SSMS).
The backup was taken on SQL Server 2025 and cannot be restored on an
older version.

1. In SSMS, right-click **Databases** and choose **Restore Database**.
2. Choose **Device**, add `database/backup/online-examination-system.bak`.
3. Restore it under any database name.
4. Open the reports in `Reports/` with Report Builder and point their
   data source at the restored database.

## Contributors

- [Jannah Ayman](https://github.com/jannah-ayman)
- [Mennatallah Ramadan](https://github.com/mennaramadan00)
- [Caroline Atef](https://github.com/caroline-atef-maged)
- [Ahmed Gamal](https://github.com/AGA7474)
- [Osama Rafat](https://github.com/OsamaRafat100)
