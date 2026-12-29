# ITI Exam System: web application

An ASP.NET Core MVC site (.NET 10) for the online examination database.
It has one area for each role: admin, instructor and student. Every
change to the data goes through a stored procedure, using Dapper.

To run it, follow [Getting started](../README.md#getting-started).

## Structure

| Folder | What it holds |
|---|---|
| `src/ITIExamSystem.Core` | Entities, validation, exam timing, grade analytics, CSV, password hashing |
| `src/ITIExamSystem.Infrastructure` | Repositories that call the stored procedures |
| `src/ITIExamSystem.Web` | Controllers, views, styles and scripts, split into `Admin`, `Instructor` and `Student` areas |
| `tests/ITIExamSystem.Tests` | Unit tests and web security tests |

## Settings

Defaults are in `src/ITIExamSystem.Web/appsettings.json`. Keep your own
values in user secrets, which override the defaults and are never committed.

| Setting | Default | Meaning |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | `Server=.`, `Database=db87568` | The database. The app never creates or changes its structure |
| `AdminAccount:Email` | `admin@iti.gov.eg` | The administrator's sign-in email |
| `AdminAccount:PasswordHash` | demo password, in `appsettings.Development.json` only | BCrypt hash. Outside development, administrator sign-in is off until you set your own |
| `Exams:AutoCloseExpired` | `false` | When `true`, the app checks every 5 minutes and closes expired attempts with grade 0 |

Before you turn on `Exams:AutoCloseExpired`, note that the backup has
open attempts in exams that have already ended. They would get grade 0.

## Rules the app adds

- Students see their grade and the correct answers only after the exam closes.
- An exam's questions and schedule are locked once it starts.
- Instructors see only the courses and groups they teach.
- Changing a password signs the account out on every other device.
- Passwords stored with an older hash are upgraded to BCrypt at the next sign-in.

## Tests

The tests need no database:

```powershell
dotnet test
```
