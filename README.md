# Online Examination System

An online examination system for the **Information Technology Institute
(ITI)**: a SQL Server database and the web application that runs on it.
It serves three roles — admin, instructor and student — and every
operation, from generating an exam to correcting it, runs through
stored procedures. This repository contains the application, the
database backup, the documentation and the reports.

- **Application:** ASP.NET Core MVC (.NET 10) with Dapper — 78 automated
  tests
- **Database:** SQL Server — 15 tables, 64 stored procedures
  (52 CRUD, 6 core procedures in `dbo`, 6 reports in `Report`)
- **Reports:** six Report Builder reports (`.rdl`)
- **Seeded data:** 600 students, 505 questions, 40 exams

## Table of contents

- [Demo video](#demo-video)
- [Application](#application)
- [Database](#database): [ERD](#entity-relationship-diagram),
  [relational schema](#relational-schema), [tables](#tables),
  [stored procedures](#stored-procedures)
- [Business rules](#business-rules)
- [Reports](#reports)
- [Repository contents](#repository-contents)
- [Getting started](#getting-started)
- [Contributors](#contributors)

---

## Demo video

[![Watch the demo video](docs/demo.jpg)](https://cdn.jsdelivr.net/gh/jannah-ayman/online-exam-platform@75451dbf3429c91604b1eb74b21c940b5ce3bde0/docs/demo.mp4)

A 90-second tour of what the admin, the instructor and the student can do,
with Arabic narration and subtitles. Click the picture to play it in the
browser, or download [docs/demo.mp4](docs/demo.mp4). It was recorded shortly
before the last interface changes, so a few labels differ.

---

## Application

A server-rendered website in `app/`, built with ASP.NET Core MVC (.NET 10)
and Dapper. Each role has its own pages:

| Role | What they can do |
|---|---|
| **Admin** | Manage branches, tracks, courses, topics, instructors and students; link tracks to branches and courses to tracks; assign instructors to courses; see every exam's results; open the six reports |
| **Instructor** | Write topics and questions, or import questions from a CSV file; generate a random exam or pick its questions; set the schedule; enroll a group; follow results, accuracy per question and each student's answers |
| **Student** | Take timed exams, flag questions for review, and submit; see grades and correct answers after the exam closes; print a transcript |

- **Data access:** every change to the data goes through a stored procedure.
  The app calls 63 of the 64 procedures and never changes the database
  structure.
- **Exam timer:** it follows the server's clock and submits the answers when
  the time runs out. Answers are kept on the device if the page reloads.
- **Security:** BCrypt password hashes, role-based access, a limit on
  sign-in attempts, and anti-forgery protection on every form.
- **Interface:** light and dark mode, phone layout, and printing.

The structure, settings and tests are described in
[app/README.md](app/README.md).

---

## Database

SQL Server, database name `db87568`: 15 tables, 20 foreign keys, 16 check
constraints and 64 stored procedures. The
[Database Dictionary](docs/database-dictionary.pdf) describes every column
and constraint.

### Entity-relationship diagram

[![Entity-relationship diagram](docs/ERD.png)](docs/ERD.png)

| Relationship | Type | Meaning |
|---|---|---|
| Branch **offers** Track | M:N | A track can run in several branches |
| Track **has** Course | M:N | The track's curriculum |
| Student, Instructor **belong to** an offering | M:1 | Each person has one branch and track |
| Instructor **teaches** | Ternary | One instructor per branch, course and track |
| Course **contains** Topic | 1:M | The course syllabus |
| Course **has** Question, Exam | 1:M | The question bank and the exams |
| Question **has** Choice | 1:M | Choice is a weak entity |
| Exam **contains** Question | M:N | The questions of an exam |
| Student **takes** Exam | M:N | Holds the grade, start time and submit time |
| Student **answers** | Ternary | The choice picked for each question in an exam |

### Relational schema

[![Relational schema](docs/Relational-Schema.png)](docs/Relational-Schema.png)

In both diagrams the password attribute is named `Password`. The column in
the database is `PasswordHash`, and it holds only a hash.

### Tables

| Table | Primary key | Foreign keys to | What it holds |
|---|---|---|---|
| `BRANCH` | `BranchID` | | ITI branches |
| `TRACK` | `TrackID` | | Study tracks |
| `COURSE` | `CourseID` | | Courses with their points and hours |
| `TOPIC` | `TopicID` | `COURSE` | Topics of each course |
| `BRANCH_TRACK` | `BranchID, TrackID` | `BRANCH`, `TRACK` | Tracks offered in each branch |
| `COURSE_TRACK` | `CourseID, TrackID` | `COURSE`, `TRACK` | Courses in each track |
| `INSTRUCTOR` | `InstructorID` | `BRANCH_TRACK` | Instructor accounts |
| `INSTRUCTOR_COURSE` | `BranchID, CourseID, TrackID` | `BRANCH_TRACK`, `COURSE_TRACK`, `INSTRUCTOR` | Who teaches what, and where |
| `STUDENT` | `StudentID` | `BRANCH_TRACK` | Student accounts, GPA and status |
| `QUESTION` | `QuestionID` | `COURSE` | The question bank: `MCQ` and `TF` |
| `CHOICE` | `QuestionID, ChoiceNo` | `QUESTION` | Four choices for `MCQ`, two for `TF` |
| `EXAM` | `ExamID` | `COURSE` | Exam window, duration and type |
| `EXAM_QUESTION` | `ExamID, QuestionID` | `EXAM`, `QUESTION` | Questions in each exam |
| `STUDENT_EXAM` | `StudentID, ExamID` | `STUDENT`, `EXAM` | Registration, times and grade |
| `STUDENT_ANSWERS` | `StudentID, ExamID, QuestionID` | `STUDENT_EXAM`, `EXAM_QUESTION`, `CHOICE` | Submitted answers |

### Design decisions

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

### Stored procedures

| Schema | Count | Purpose |
|---|---|---|
| `CRUD` | 52 | Select, insert, update and delete for the tables |
| `dbo` | 6 | The exam workflow |
| `Report` | 6 | One procedure for each report |

The exam workflow procedures:

| Procedure | What it does |
|---|---|
| `SP_ExamGeneration` | Creates an exam with random questions from the course bank |
| `SP_ExamRegisterBranchTrack` | Registers an eligible branch/track cohort |
| `SP_ExamStart` | Checks registration and window, stamps the start time |
| `SP_ExamAnswers` | Submits answers and triggers correction, one transaction |
| `SP_ExamCorrection` | Calculates the percentage grade |
| `SP_CloseUnsubmittedExams` | Closes an exam; absent students receive 0 |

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

## Reports

Six Report Builder reports in `Reports/`. The admin pages of the
application show the same six reports, with CSV export and printing.

| Report | Shows | Procedure |
|---|---|---|
| `GetStudentsByDep.rdl` | Students of a department (track) | `SP_GetStudentByDepartment` |
| `GetStudentGrades.rdl` | A student's grades in all courses | `SP_GetStudentAllcoursesGrade` |
| `GetInstructorCourses.rdl` | An instructor's courses and number of students | `SP_GetInstructorCourses` |
| `GetCourseTopics.rdl` | Topics of a course | `SP_GetTopicsByCourseId` |
| `ExamQuestions.rdl` | An exam's questions and choices, for printing | `SP_GetExamQuestions` |
| `GetStudentExamAnswers.rdl` | A student's answers in an exam, with points, marked right or wrong | `SP_GetStudentExamAnswers` |

---

## Repository contents

| Path | What it is |
|---|---|
| `app/` | The web application: source code and tests |
| `database/backup/` | The database backup, 25 December 2026 |
| `docs/ERD.png` | Entity-relationship diagram |
| `docs/Relational-Schema.png` | Relational schema |
| `docs/database-dictionary.pdf` | Database Dictionary, updated 29 December 2026 |
| `docs/demo.mp4` | Demo video |
| `Reports/` | The six Report Builder reports |

---

## Getting started

You need SQL Server 2025, SQL Server Management Studio (SSMS) and the
[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
The backup was taken on SQL Server 2025 and cannot be restored on an
older version.

### 1. Restore the database

1. In SSMS, right-click **Databases** and choose **Restore Database**.
2. Choose **Device**, add `database/backup/online-examination-system.bak`.
3. Restore it as `db87568`, the name the application and the reports use.

### 2. Run the application

In PowerShell, from the repository folder:

```powershell
cd app
dotnet build
```

Choose an administrator password. Only its hash is saved, on your
computer and outside the repository:

```powershell
Add-Type -Path "$HOME\.nuget\packages\bcrypt.net-next\4.2.0\lib\net462\BCrypt-Net-Next.dll"
$hash = [BCrypt.Net.BCrypt]::HashPassword((Read-Host "Administrator password"), 12)
dotnet user-secrets set "AdminAccount:PasswordHash" $hash --project src/ITIExamSystem.Web
```

If your SQL Server is not the default instance, set its name too. This
example is for SQL Server Express:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.\SQLEXPRESS;Database=db87568;Trusted_Connection=True;TrustServerCertificate=True;" --project src/ITIExamSystem.Web
```

Start the site, open <http://localhost:5222> and sign in as
`admin@iti.gov.eg`:

```powershell
dotnet run --project src/ITIExamSystem.Web
```

To sign in as an instructor or a student, set a new password for that
account from the admin pages first.

### 3. Open the reports

Open the files in `Reports/` with Report Builder. They connect to
`.\SQLExpress`; if your server has another name, change the data source.

## Contributors

- [Jannah Ayman](https://github.com/jannah-ayman)
- [Mennatallah Ramadan](https://github.com/mennaramadan00)
- [Caroline Atef](https://github.com/caroline-atef-maged)
- [Ahmed Gamal](https://github.com/AGA7474)
- [Osama Rafat](https://github.com/OsamaRafat100)
