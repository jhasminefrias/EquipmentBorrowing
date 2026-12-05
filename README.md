# Equipment Borrowing

Laboratory Activity 1: From Requirements to Application Structure

This project is my starting structure for a Campus Equipment Borrowing System. The goal is not to finish the full system yet, but to organize the code properly before adding a desktop UI or a database later.

## Part A: System Analysis

### Actors

| Actor | What the actor expects from the system |
| --- | --- |
| Student | Can request to borrow equipment if the item is available and the student is allowed to borrow. |
| Laboratory staff or system operator | Can rely on the system to record borrowings and update the equipment status when items are borrowed or returned. |

### Use Cases

| Use Case | Primary Actor | Preconditions | Main Action | Expected Result | Possible Failure |
| --- | --- | --- | --- | --- | --- |
| Borrow Equipment | Student | Student and equipment records exist. Equipment may be available. | Student requests to borrow a selected equipment item. | Borrowing is created and equipment becomes unavailable. | Student does not exist, student is not allowed, equipment does not exist, equipment is unavailable, or maximum active borrowings has been reached. |
| Return Equipment | Laboratory staff or system operator | Active borrowing record exists. | Returned item is recorded in the system. | Borrowing is marked returned and equipment becomes available again. | Borrowing does not exist or has already been returned. |
| Find Available Equipment | Student | Equipment records exist. | Student or operator searches for equipment that can be borrowed. | Available equipment is shown. | No equipment exists or all matching equipment is unavailable. |

### Domain Concepts

| Concept | Information contained | Rules or state | Not responsible for |
| --- | --- | --- | --- |
| Student | Id, student number, full name, borrowing privilege, maximum active borrowings | Keeps the student's borrowing status and allowed active borrowing limit. | Should not handle database access, UI actions, or borrowing approval by itself. |
| Equipment | Id, asset tag, name, availability | Can be marked borrowed or available. It should not be borrowed if it is already unavailable. | Should not decide whether a student is allowed to borrow. |
| Borrowing | Id, student id, equipment id, date borrowed, expected return date, status, date returned | Starts as active and can later be marked returned. The expected return date should not be earlier than the borrowed date. | Should not load student or equipment records from storage. |

## Solution Structure

```text
EquipmentBorrowing/
|-- EquipmentBorrowing.sln
|-- README.md
|-- src/
|   |-- EquipmentBorrowing.Domain/
|   |-- EquipmentBorrowing.Application/
|   |-- EquipmentBorrowing.Infrastructure/
|   `-- EquipmentBorrowing.Console/
`-- tests/
    `-- EquipmentBorrowing.Tests/
```

### Domain

`EquipmentBorrowing.Domain` contains the main business concepts: `Student`, `Equipment`, `Borrowing`, and `BorrowingStatus`. I placed the basic rules and state here because these things belong to the actual borrowing problem, not to the UI or database.

### Application

`EquipmentBorrowing.Application` contains the use-case logic. The main service here is `BorrowEquipmentService`, which checks the borrowing rules and uses repository interfaces to get or save data.

### Infrastructure

`EquipmentBorrowing.Infrastructure` contains technical implementations. For now, it uses in-memory repositories so the program can run without SQLite, Entity Framework Core, or another database.

### Tests

`EquipmentBorrowing.Tests` is the initial test project structure. I added a simple test-style method to show how the service could be checked without using a UI or database.

## Dependency Direction

```text
Executable / Future UI
          |
          v
    Application
          |
          v
       Domain

Infrastructure
          |
          v
Application interfaces and Domain
```

The domain project stays independent. The application project depends on the domain project. Infrastructure depends on the application interfaces and domain models because it provides the repository implementations. The console project connects the layers together only for demonstration.

## Use Case Mapping

Actor: Student

Use Case: Borrow Equipment

Application Service: `BorrowEquipmentService`

Domain Objects Used: `Student`, `Equipment`, `Borrowing`, `BorrowingStatus`

Repository Interfaces Used: `IStudentRepository`, `IEquipmentRepository`, `IBorrowingRepository`

Infrastructure Implementations Used: `InMemoryStudentRepository`, `InMemoryEquipmentRepository`, `InMemoryBorrowingRepository`

## Reflection

The application service should depend on repository interfaces instead of directly depending on a database implementation because the borrowing use case should not care where the data comes from. The same service should still make sense whether the data is stored in memory, SQLite, files, or another source.

If SQLite were added later, the domain models, repository interfaces, and `BorrowEquipmentService` could stay mostly the same. The main change would be adding SQLite repository classes inside the infrastructure project.

Avalonia views would eventually belong in a separate UI project, such as `EquipmentBorrowing.Desktop` or `EquipmentBorrowing.Avalonia`.

An Avalonia button should not directly execute database queries. The button should call an application service instead. This keeps the UI focused on user actions and leaves the business rules in the application layer.

The `BorrowEquipmentService.BorrowAsync` method represents the actual business operation requested by the actor. It checks the rules, creates the borrowing record, and updates equipment availability through the repository interfaces.

## Running the Demonstration

Install the .NET 8 SDK, then run:

```bash
dotnet build
dotnet run --project src/EquipmentBorrowing.Console
```

The console program demonstrates one successful borrowing request and failure cases for unavailable equipment and a student who is not allowed to borrow, as well as equipment return use cases.

---

# Laboratory Activity 2: Extending the Application with Avalonia UI and MVVM

This activity extends the Campus Equipment Borrowing System by building a presentation layer on top of the established architecture from Laboratory Activity 1, using Avalonia UI and the Model-View-ViewModel (MVVM) pattern with `CommunityToolkit.Mvvm`.

## 1. Desktop Project

### Responsibility of `EquipmentBorrowing.Desktop`
`EquipmentBorrowing.Desktop` acts as the presentation layer and the application composition root. Its primary responsibilities include:
- **Displaying information**: Rendering equipment inventory, student choices, active borrowings, and operational statuses using XAML layouts and data templates.
- **Collecting user input**: Receiving selections for borrowers, items, and loan dates through input controls like `ComboBox`, `ListBox`, and `DatePicker`.
- **Managing presentation state**: Tracking view-specific state (such as selected records, error messages, and view switching) inside ViewModels.
- **Invoking application operations**: Forwarding user intentions to the application layer via command bindings (`IAsyncRelayCommand`) that invoke application services.
- **Providing user-facing feedback**: Differentiating between presentation-level issues (e.g., missing input) and business-level outcomes (e.g., rule violations or successful approvals) with clear feedback banners.
- **Application Composition Root (`App.axaml.cs`)**: Centralizing dependency registration using `Microsoft.Extensions.DependencyInjection`, registering repositories as singletons to ensure in-memory state persists between views.

### Interaction with Existing Projects
- **References `EquipmentBorrowing.Application`**: ViewModels consume application services (`BorrowEquipmentService`, `ReturnEquipmentService`) and repository abstractions (`IEquipmentRepository`, `IStudentRepository`, `IBorrowingRepository`).
- **References `EquipmentBorrowing.Infrastructure`**: Referenced only at the composition root (`App.axaml.cs`) to wire concrete repository implementations (`InMemoryEquipmentRepository`, `InMemoryBorrowingRepository`, `InMemoryStudentRepository`) into the DI container.
- **Indirectly depends on `EquipmentBorrowing.Domain`**: Uses domain models (`Equipment`, `Student`, `Borrowing`) passed to and from the application services, without altering domain logic.
- **Strict Boundary**: Neither `EquipmentBorrowing.Domain` nor `EquipmentBorrowing.Application` references Avalonia or the Desktop project.

## 2. Updated Architecture

```text
  Avalonia View (EquipmentView / BorrowingsView / MainWindow)
        |
        | Data Binding / Commands
        v
    ViewModel (EquipmentViewModel / BorrowingsViewModel / MainWindowViewModel)
        |
        | Application Operation (Requests / Results)
        v
Application Service (BorrowEquipmentService / ReturnEquipmentService)
        |
        +-----------------------------------> Domain (Student, Equipment, Borrowing)
        |
        v
Repository Interfaces (IStudentRepository, IEquipmentRepository, IBorrowingRepository)
        ^
        | Implemented by
        |
Infrastructure Implementation (InMemoryStudentRepository, InMemoryEquipmentRepository, InMemoryBorrowingRepository)
```

## 3. Borrow Equipment Flow

From the moment the user clicks the **"Borrow Equipment"** button in `EquipmentView`:

1. **User Interaction**: The user selects a student from the borrower dropdown, selects an equipment item from the list, chooses an expected return date, and clicks **Borrow Equipment**.
2. **View to ViewModel**: The button click triggers `BorrowCommand` on `EquipmentViewModel` via XAML command binding.
3. **Presentation Validation**: `EquipmentViewModel` checks that a student, equipment, and expected return date have been selected and that the return date is not earlier than today. If missing, it immediately sets an error message and stops without calling the application layer.
4. **Service Invocation**: `EquipmentViewModel` packages the user input into a `BorrowEquipmentRequest` and awaits `_borrowEquipmentService.BorrowAsync(request)`.
5. **Application Business Validation**:
   - The service fetches the student record from `IStudentRepository` and verifies the student exists and has borrowing privileges.
   - The service fetches the equipment record from `IEquipmentRepository` and verifies the item exists and is marked available.
   - The service queries `IBorrowingRepository` to check if the student has exceeded their active borrowing quota.
6. **Domain State Mutation**: If all rules pass, the service creates a new `Borrowing` domain entity and invokes `equipment.MarkBorrowed()`.
7. **Repository Persistence**: The service persists the new borrowing through `_borrowingRepository.AddAsync` and updates the equipment state through `_equipmentRepository.UpdateAsync`.
8. **Result Returned**: The service returns a `BorrowEquipmentResult` indicating success or failure.
9. **UI Refresh & User Feedback**: `EquipmentViewModel` inspects the result:
   - On success: Displays a confirmation banner, reloads the equipment collection from the repository (which now displays "Borrowed" in red), and clears transient inputs.
   - On failure: Displays the specific business rejection reason provided by the service in an alert banner.

## 4. Return Equipment Flow

From the moment the user clicks the **"Return Equipment"** button in `ActiveBorrowingsView`:

1. **User Interaction**: The user navigates to the "Active Borrowings" section, selects an active borrowing record from the list, confirms the return date, and clicks **Return Equipment**.
2. **View to ViewModel**: The button triggers `ReturnCommand` on `BorrowingsViewModel` via command binding.
3. **Presentation Validation**: `BorrowingsViewModel` verifies that a borrowing record is selected and a valid date is specified.
4. **Service Invocation**: `BorrowingsViewModel` constructs a `ReturnEquipmentRequest` containing the `BorrowingId` and `ReturnDate`, and awaits `_returnEquipmentService.ReturnAsync(request)`.
5. **Application Business Validation**:
   - `ReturnEquipmentService` retrieves the borrowing record from `IBorrowingRepository` and checks that it exists and has not already been returned (`Status == Active`).
   - The service retrieves the associated equipment record from `IEquipmentRepository`.
6. **Domain State Mutation**:
   - The borrowing entity transitions to returned status via `borrowing.MarkReturned(request.ReturnDate)`.
   - The equipment entity is marked available via `equipment.MarkAvailable()`.
7. **Repository Persistence**: The service persists the changes via `_borrowingRepository.UpdateAsync(borrowing)` and `_equipmentRepository.UpdateAsync(equipment)`.
8. **Result Returned**: The service returns `ReturnEquipmentResult.Success(...)` (or failure).
9. **UI Refresh & User Feedback**: `BorrowingsViewModel` displays a success confirmation and re-queries `_borrowingRepository.GetActiveBorrowingsAsync()`. The returned item immediately disappears from the active borrowings list. When navigating back to the Equipment Directory, the item's badge reflects "Available".

## 5. Architectural Reflection

### 1. Why should the View not call a repository directly?
Directly calling a repository from the View couples the graphical presentation directly to data retrieval logic, bypassing business rules and application validation. It also makes automated UI testing difficult and violates separation of concerns. The View's sole duty is presenting UI elements and capturing user inputs.

### 2. Why should business rules not be implemented in the ViewModel?
Business rules (such as checking active borrowing quotas, determining borrowing eligibility, or enforcing minimum return dates) define the domain problem and core business logic. If placed in the ViewModel, those rules cannot be reused across other interfaces (e.g., CLI tools, background workers, web APIs) and risk being duplicated or inconsistently applied.

### 3. What is the responsibility of the ViewModel?
The ViewModel acts as the bridge between the View and the Application Service. It maintains presentation state (e.g., selected items, loading states, input validation errors, and observable collections), translates user gestures into executable commands, delegates business operations to application services, and formats results into user-facing messages.

### 4. Why can the existing Application layer work without knowing that Avalonia is being used?
The Application layer depends solely on Domain entities and repository abstractions (`IEquipmentRepository`, etc.). It communicates using standard C# types, records, and tasks. Because it has no references to Avalonia, XAML, or any presentation framework, it is completely decoupled and unaware of whether its caller is Avalonia, WPF, a console app, or a web service.

### 5. What advantage is gained from registering dependencies in one composition point?
Registering dependencies in a single composition root (`App.axaml.cs`) provides centralized configuration, simplifies lifetime management (such as registering singleton in-memory repositories so state persists across views), and enables loose coupling throughout the application. It also makes swapping out components (e.g., changing in-memory repositories to database repositories) trivial without modifying the consumer classes.

### 6. If the in-memory repository were replaced by SQLite later, which parts of the current interface should remain largely unchanged?
The entire UI layer (`EquipmentView`, `BorrowingsView`, `MainWindow`), all ViewModels (`EquipmentViewModel`, `BorrowingsViewModel`, `MainWindowViewModel`), and all Application Services (`BorrowEquipmentService`, `ReturnEquipmentService`) would remain completely unchanged. Only the Infrastructure project would introduce SQLite-backed implementations of `IEquipmentRepository`, `IStudentRepository`, and `IBorrowingRepository`, and `App.axaml.cs` would register those new implementations.

## Running the Avalonia Desktop Application

To launch the desktop interface:

```bash
dotnet run --project src/EquipmentBorrowing.Desktop
```

---

# Laboratory Activity 3: From In-Memory Data to Persistent Storage

This activity extends the Campus Equipment Borrowing System by introducing persistent relational storage using **SQLite** and **Entity Framework Core (EF Core)**, replacing the temporary in-memory repositories while preserving the established clean architecture.

## 1. Relational Database Design

### Database Diagram

```text
+-----------------------------------+          +--------------------------------------+
|             STUDENTS              |          |              EQUIPMENT               |
+-----------------------------------+          +--------------------------------------+
| Id (PK, INTEGER, AUTOINCREMENT)   |          | Id (PK, INTEGER, AUTOINCREMENT)      |
| StudentNumber (TEXT, UNIQUE, REQ) |          | AssetTag (TEXT, UNIQUE, REQ)         |
| FullName (TEXT, REQ)              |          | Name (TEXT, REQ)                     |
| IsAllowedToBorrow (INTEGER, REQ)  |          | IsAvailable (INTEGER, REQ)           |
| MaximumActiveBorrowings (INT, REQ)|          +--------------------------------------+
+-----------------------------------+                             | 1
                  | 1                                             |
                  |                                               |
                  |               +-------------------------------+
                  |               |
                  | *             | *
+----------------------------------------------------+
|                    BORROWINGS                      |
+----------------------------------------------------+
| Id (PK, INTEGER, AUTOINCREMENT)                    |
| StudentId (FK -> Students.Id, INTEGER, REQ)        |
| EquipmentId (FK -> Equipment.Id, INTEGER, REQ)     |
| DateBorrowed (TEXT, REQ)                           |
| ExpectedReturnDate (TEXT, REQ)                     |
| Status (INTEGER, REQ)                              |
| DateReturned (TEXT, NULLABLE)                      |
+----------------------------------------------------+
```

### Table Definitions & Constraints
- **Students Table**:
  - `Id`: Primary Key, auto-incrementing integer.
  - `StudentNumber`: Unique business identifier, required, max length 20.
  - `FullName`: Required string, max length 100.
  - `IsAllowedToBorrow`: Required boolean flag.
  - `MaximumActiveBorrowings`: Required integer limit.
- **Equipment Table**:
  - `Id`: Primary Key, auto-incrementing integer.
  - `AssetTag`: Unique barcode/asset identifier, required, max length 30.
  - `Name`: Required descriptive name, max length 100.
  - `IsAvailable`: Required boolean availability state.
- **Borrowings Table**:
  - `Id`: Primary Key, auto-incrementing integer.
  - `StudentId`: Foreign Key referencing `Students(Id)`.
  - `EquipmentId`: Foreign Key referencing `Equipment(Id)`.
  - `DateBorrowed` & `ExpectedReturnDate`: Required `DateOnly` ISO format strings.
  - `Status`: Integer enum (`0 = Active`, `1 = Returned`).
  - `DateReturned`: Nullable string.
  - Index on `(StudentId, Status)` for fast active-borrowing lookups.

---

## 2. SQLite and EF Core Integration

EF Core was added to the `EquipmentBorrowing.Infrastructure` project via NuGet:
- `Microsoft.EntityFrameworkCore.Sqlite`: The SQLite database provider.
- `Microsoft.EntityFrameworkCore.Design`: Provides design-time tooling for generating and executing migrations.

The database file `equipment_borrowing.db` is stored locally in the application's runtime folder.

---

## 3. DbContext Responsibility

`EquipmentBorrowingDbContext` is the central gateway to the database. Its responsibilities are:
- Exposing `DbSet<Student>`, `DbSet<Equipment>`, and `DbSet<Borrowing>` collections.
- Mapping Domain classes to relational tables using entity configurations (`IEntityTypeConfiguration<T>`).
- Managing database connections, transactions, and tracking entity states.
- Translating LINQ queries into optimized SQLite SQL statements.

---

## 4. Repository Transition

The repository layer was transitioned seamlessly:

```text
Repository Interface (Application Layer)
       │
       ▼
Previously: InMemoryRepository  ──► List<T> in RAM (lost on application exit)
Now:        EfRepository        ──► DbContext ──► SQLite (persisted to disk)
```

Because `BorrowEquipmentService`, `ReturnEquipmentService`, and all ViewModels depend exclusively on `IStudentRepository`, `IEquipmentRepository`, and `IBorrowingRepository`, **not a single line of business or UI code needed to be rewritten**.

---

## 5. Migration Process

Database migrations were created and applied using the .NET CLI:

1. **Create the Migration**:
   ```bash
   dotnet ef migrations add InitialCreate --project src/EquipmentBorrowing.Infrastructure --startup-project src/EquipmentBorrowing.Desktop
   ```
2. **Apply the Migration to SQLite**:
   ```bash
   dotnet ef database update --project src/EquipmentBorrowing.Infrastructure --startup-project src/EquipmentBorrowing.Desktop
   ```

---

## 6. Generated SQL Inspection

### Example 1: Active Borrowings Query
- **LINQ Query:**
  ```csharp
  var active = await _context.Borrowings
      .AsNoTracking()
      .Where(b => b.Status == BorrowingStatus.Active)
      .ToListAsync();
  ```
- **Generated SQL:**
  ```sql
  SELECT "b"."Id", "b"."DateBorrowed", "b"."DateReturned", "b"."EquipmentId", "b"."ExpectedReturnDate", "b"."Status", "b"."StudentId"
  FROM "Borrowings" AS "b"
  WHERE "b"."Status" = 0;
  ```
- **Explanation:** EF Core translates the LINQ `.Where()` expression into an SQL `WHERE "b"."Status" = 0` clause, retrieving all records matching the `Active` enum value.

### Example 2: Count Active Borrowings by Student
- **LINQ Query:**
  ```csharp
  int count = await _context.Borrowings
      .AsNoTracking()
      .CountAsync(b => b.StudentId == studentId && b.Status == BorrowingStatus.Active);
  ```
- **Generated SQL:**
  ```sql
  SELECT COUNT(*)
  FROM "Borrowings" AS "b"
  WHERE "b"."StudentId" = @__studentId_0 AND "b"."Status" = 0;
  ```
- **Explanation:** EF Core executes a parameter-safe aggregate query directly in the database engine, returning only a scalar integer count instead of loading entities into memory.

---

## 7. Tracking vs. No-Tracking Queries

- **Read-Only Queries (`AsNoTracking()`):** Used in `GetAllAsync()` and `GetActiveBorrowingsAsync()`. Since items are displayed on the UI without immediate direct in-context mutation, disabling change tracking saves memory and significantly speeds up query execution.
- **Tracking Queries:** Used in `GetByIdAsync()`. When borrowing or returning equipment, the entities must be fetched with tracking enabled so EF Core detects status changes (`MarkBorrowed()`, `MarkReturned()`) when `SaveChangesAsync()` is called.

---

## 8. Persistence Demonstration

Persistence was verified through the following test:
1. Launched the application and borrowed a piece of equipment.
2. Verified that the equipment marked as "Borrowed" and appeared in "Active Borrowings".
3. Closed the application completely.
4. Re-launched the application.
5. Observed that the equipment remained marked as "Borrowed" and the active borrowing record persisted from the SQLite database.
6. Processed a return, restarted the application again, and confirmed the returned state remained stored.

---

## 9. Architectural Reflection

1. **Why did the application not need to be completely rewritten when SQLite was introduced?**
   Because the application follows the Dependency Inversion Principle. The application services and ViewModels depend on repository abstractions (`interfaces`), not concrete storage classes. Replacing in-memory storage with SQLite only required writing new repository implementations behind those same interfaces.

2. **Why should the ViewModel not use DbContext directly?**
   Using `DbContext` inside ViewModels tightly couples the user interface directly to the database. This would bypass application business logic and validation, break unit testing, and leak database concerns into the presentation layer.

3. **What responsibility does the repository implementation now perform?**
   The repository mediates between the domain/application layer and the data mapping layer. It translates high-level domain operations into EF Core LINQ queries, coordinates change saving, and hides EF Core and SQLite details from the rest of the application.

4. **What is the purpose of an EF Core migration?**
   An EF Core migration keeps the database schema synchronized with the C# model classes in a version-controlled, repeatable manner without manually writing DDL scripts.

5. **Why are foreign keys important in the borrowing database?**
   Foreign keys enforce referential integrity. They guarantee that every borrowing record points to a real student and a real equipment item, preventing orphan records or invalid loan transactions.

6. **Why can a read-only query benefit from `AsNoTracking()`?**
   `AsNoTracking()` informs EF Core not to store snapshot copies of entity instances in the change tracker. This reduces memory allocation and eliminates unnecessary change detection overhead.

7. **What would happen to the rest of the application if the SQLite implementation were replaced later by another database provider?**
   Only the configuration in the Infrastructure layer and the connection string in the composition root (`App.axaml.cs`) would change (e.g., swapping `.UseSqlite()` for `.UseNpgsql()` or `.UseSqlServer()`). All domain models, interfaces, application services, ViewModels, and Avalonia Views would remain completely untouched.




---

# Laboratory Activity 4: Advanced Data-Driven Workflows and PostgreSQL Integration

## 1. Overview of Changes
Laboratory Activity 4 transitioned the Campus Equipment Borrowing System from local SQLite storage to an enterprise-grade relational database engine powered by **PostgreSQL** (via `Npgsql.EntityFrameworkCore.PostgreSQL`). The update expands domain capabilities, adds atomic multi-item loan transactions, enforces database-level partial unique constraints, and preserves historical records without hard deletion.

---

## 2. PostgreSQL Configuration & Secret-Free Architecture
- **Provider:** `Npgsql.EntityFrameworkCore.PostgreSQL` version 8.0.8.
- **Secret-Free Connection:** In accordance with the non-disclosure of credentials in repository code, connection strings fall back to local development defaults but are primarily read from the environment variable:
  ```csharp
  string connectionString = Environment.GetEnvironmentVariable("EQUIPMENT_DB_CONNECTION")
      ?? "Host=localhost;Port=5432;Database=equipment_borrowing;Username=postgres;Password=postgres";
  ```
- **Execution & Migration:**
  - Tools: `dotnet-ef` CLI version 8.0.8.
  - Migration name: `PostgreSqlInitialCreate`.
  - Apply command:
    ```powershell
    dotnet ef database update --project src/EquipmentBorrowing.Infrastructure --startup-project src/EquipmentBorrowing.Desktop
    ```

---

## 3. Database Schema Constraints & Partial Indexing
1. **Student Uniqueness (BR-01):** Case-insensitive unique index on `StudentNumber`.
2. **Equipment Uniqueness (BR-05):** Unique index on `AssetTag`.
3. **Single Active Borrowing Enforcement (BR-10 & BR-16):**
   PostgreSQL enforces at the database level that an equipment item can have at most one active borrowing at any given moment using a partial unique index:
   ```csharp
   builder.HasIndex(b => b.EquipmentId)
       .IsUnique()
       .HasFilter("\"Status\" = 0");
   ```
4. **Referential Integrity & Foreign Keys (BR-14):** `StudentId` and `EquipmentId` reference parent records with `DeleteBehavior.Restrict`, strictly prohibiting hard-deleting active or historical loan participants.

---

## 4. Atomic Multi-Item Transactions & Clean Architecture (BR-12 & BR-15)
To satisfy Clean Architecture principles without leaking Entity Framework or PostgreSQL dependencies into `EquipmentBorrowing.Application`:
- **Unit of Work Abstraction (`IUnitOfWork`):** Defined in the Application layer, exposing transaction control (`BeginTransactionAsync`, `CommitAsync`, `RollbackAsync`).
- **Concrete Implementation (`UnitOfWork`):** Implemented in `EquipmentBorrowing.Infrastructure.Persistence` wrapping EF Core's `IDbContextTransaction`.
- **Atomic Multi-Item Checkout Service (`CheckOutMultipleEquipmentService`):**
  - Validates minimum two distinct items (BR-12).
  - Validates return date later than borrow date (BR-11).
  - Validates student existence, eligibility, and active loan limits (BR-08, BR-09).
  - Executes all item updates and borrowing records inside a single transaction. If any item is unavailable or an error occurs, the entire transaction rolls back cleanly with zero partial writes.

---

## 5. Dependency Injection & Context Lifetimes
- **`EquipmentBorrowingDbContext`:** Registered with **Scoped** lifetime to ensure one shared context instance per transaction/request scope.
- **Repositories & Unit of Work:** Registered with **Scoped** lifetime (`IStudentRepository`, `IEquipmentRepository`, `IBorrowingRepository`, `IUnitOfWork`).
- **Application Services:** Registered with **Transient** lifetime (`BorrowEquipmentService`, `ReturnEquipmentService`, `StudentManagementService`, `EquipmentManagementService`, `CheckOutMultipleEquipmentService`).
- **ViewModels:** Registered with **Transient** lifetime for child views and **Singleton** for root navigation.

---

## 6. Lab 4 Use Case Traceability Matrix

| Use Case | Description | Primary Classes / Services Involved | Rules Enforced |
|---|---|---|---|
| **UC-01** | Browse Equipment Catalog | `EfEquipmentRepository.GetAllAsync` | BR-05, BR-06 |
| **UC-02** | View Available Equipment | `EfEquipmentRepository.GetAvailableAsync` | BR-07, BR-10 |
| **UC-03** | Issue Single Equipment Loan | `BorrowEquipmentService`, `EfBorrowingRepository` | BR-08, BR-09, BR-10, BR-11 |
| **UC-04** | View Active Loans | `EfBorrowingRepository.GetActiveBorrowingsAsync` | BR-14, BR-16 |
| **UC-05** | Return Equipment | `ReturnEquipmentService`, `EfBorrowingRepository` | BR-10, BR-13, BR-14 |
| **UC-06** | Multi-Item Atomic Checkout | `CheckOutMultipleEquipmentService`, `IUnitOfWork` | BR-08, BR-09, BR-11, BR-12, BR-15 |
| **UC-07** | View Student Loan History | `EfBorrowingRepository.GetByStudentIdAsync` | BR-14, BR-19 |
| **UC-08** | View Equipment Loan History| `EfBorrowingRepository.GetByEquipmentIdAsync`| BR-14, BR-19 |
| **UC-09** | Search & Filter Borrowings | `EfBorrowingRepository.SearchAsync` | BR-17 |
| **UC-12** | Register Student | `StudentManagementService.RegisterStudentAsync` | BR-01, BR-02 |
| **UC-13** | Edit Student Info | `StudentManagementService.UpdateStudentInfoAsync`| BR-01, BR-02, BR-03 |
| **UC-14** | Toggle Student Eligibility | `StudentManagementService.SetBorrowingEligibilityAsync` | BR-04, BR-08 |
| **UC-15** | Register Equipment | `EquipmentManagementService.RegisterEquipmentAsync` | BR-05, BR-06 |
| **UC-16** | Edit Equipment Info | `EquipmentManagementService.UpdateEquipmentInfoAsync` | BR-05, BR-06, BR-07 |

---

# Laboratory Activity 5: API Integration and Acceptance Testing

Laboratory Activity 5 advances the Campus Equipment Borrowing System by introducing an **ASP.NET Core REST API** (`EquipmentBorrowing.Api`) over the existing domain logic and PostgreSQL infrastructure. The Avalonia Desktop application (`EquipmentBorrowing.Desktop`) has been refactored into a **pure asynchronous HTTP client**, completely decoupling the presentation layer from direct database connections, Entity Framework Core, and SQL queries.

---

## 1. System Architecture & Tier Decoupling

The solution is divided into distinct, loosely-coupled layers:

```text
+-----------------------------------------------------------------------+
|              PRESENTATION LAYER (EquipmentBorrowing.Desktop)          |
|  - Avalonia UI (XAML Views & ViewModels with CommunityToolkit.Mvvm)   |
|  - IApiClient / ApiClient (Pure asynchronous HTTP via HttpClient)      |
|  - NO DbContext, NO SQL, NO direct PostgreSQL/Npgsql dependencies     |
+-----------------------------------------------------------------------+
                                   │
                                   │ HTTP / JSON (REST API /api/v1)
                                   ▼
+-----------------------------------------------------------------------+
|                    API HOST (EquipmentBorrowing.Api)                  |
|  - ASP.NET Core 8 Web API Controllers with OpenAPI / Swagger UI       |
|  - Global Exception & Error Handling Middleware ({ "code", "message" })|
|  - Request Validation, Status Code Mapping (200, 201, 400, 404, 409)  |
+-----------------------------------------------------------------------+
                                   │
                                   │ C# Method Calls / DTOs
                                   ▼
+-----------------------------------------------------------------------+
|              APPLICATION LAYER (EquipmentBorrowing.Application)       |
|  - Domain Services: BorrowEquipmentService, ReturnEquipmentService   |
|  - Multi-Item Atomic Checkout: CheckOutMultipleEquipmentService       |
|  - Management Services: StudentManagementService, EquipmentManagement |
|  - Abstractions: IStudentRepository, IEquipmentRepository, IUnitOfWork |
+-----------------------------------------------------------------------+
                                   │
                                   │ Entity State Tracking & LINQ
                                   ▼
+-----------------------------------------------------------------------+
|            INFRASTRUCTURE LAYER (EquipmentBorrowing.Infrastructure)   |
|  - EquipmentBorrowingDbContext (EF Core 8 with Npgsql)                 |
|  - PostgreSQL Repositories, Migrations, UnitOfWork (IDbContextTrans)  |
|  - Database Constraints: Partial Unique Indexes, Foreign Key Restrict  |
+-----------------------------------------------------------------------+
                                   │
                                   │ TCP / SQL (Port 5432)
                                   ▼
+-----------------------------------------------------------------------+
|                     DATABASE ENGINE (PostgreSQL)                      |
|  - Tables: Students, Equipment, Borrowings, __EFMigrationsHistory     |
+-----------------------------------------------------------------------+
```

### Architectural Boundaries
1. **Desktop Independence:** `EquipmentBorrowing.Desktop` only references `System.Net.Http` and standard BCL types. It communicates with the backend solely over HTTP via `IApiClient`.
2. **API Host Responsibility:** `EquipmentBorrowing.Api` hosts the endpoints, handles serialization (`System.Text.Json`), maps routes under `/api/v1`, and provides Swagger documentation.
3. **Application & Domain Integrity:** All business rules (BR-01 to BR-19) remain enforced in the application and domain layers, backed by PostgreSQL partial indexes and transactional unit of work.

---

## 2. Configuration & Secret-Free Architecture

To adhere to security best practices and prevent credentials from leaking into source control:

### Environment Variables
| Variable | Purpose | Default / Fallback |
|---|---|---|
| `EQUIPMENT_DB_CONNECTION` | PostgreSQL connection string used by `EquipmentBorrowing.Api` | `Host=localhost;Port=5432;Database=equipment_borrowing;Username=postgres;Password=postgres` |
| `EQUIPMENT_API_URL` | Base URL used by `EquipmentBorrowing.Desktop` | `http://localhost:5000/api/v1/` |

### Setting Environment Variables (Optional)
In PowerShell:
```powershell
$env:EQUIPMENT_DB_CONNECTION="Host=localhost;Port=5432;Database=equipment_borrowing;Username=myuser;Password=mypassword"
$env:EQUIPMENT_API_URL="http://localhost:5000/api/v1/"
```

In Linux / macOS Bash:
```bash
export EQUIPMENT_DB_CONNECTION="Host=localhost;Port=5432;Database=equipment_borrowing;Username=myuser;Password=mypassword"
export EQUIPMENT_API_URL="http://localhost:5000/api/v1/"
```

---

## 3. How to Run the System

### Prerequisites
- **.NET 8.0 SDK** (verify with `dotnet --version`)
- **PostgreSQL 14+** running locally on port `5432` with a database named `equipment_borrowing`

### Step 1: Apply Database Migrations
Ensure the database schema is up-to-date:
```powershell
dotnet ef database update --project src/EquipmentBorrowing.Infrastructure --startup-project src/EquipmentBorrowing.Api
```

### Step 2: Start the Web API
Launch the REST API server:
```powershell
dotnet run --project src/EquipmentBorrowing.Api --urls "http://localhost:5000"
```
The API starts listening at `http://localhost:5000`.

### Step 3: Explore API Documentation (Swagger / OpenAPI)
Open your web browser and navigate to:
```text
http://localhost:5000/swagger
```
- Interactive Swagger UI is available to inspect and test all 16 endpoints.
- Raw OpenAPI JSON specification is available at `http://localhost:5000/swagger/v1/swagger.json`.

### Step 4: Run the Avalonia Desktop Client
In a separate terminal window, launch the desktop interface:
```powershell
dotnet run --project src/EquipmentBorrowing.Desktop
```
The Avalonia UI will connect asynchronously to `http://localhost:5000/api/v1/` to load students, equipment inventory, and active borrowings.

---

## 4. API Endpoint Contract Catalog (API-01 to API-16)

All endpoints use JSON over HTTP, UTF-8, and are prefixed with `/api/v1`.
Error responses strictly follow the contract shape:
```json
{
  "code": "ERROR_CODE",
  "message": "Human-readable explanation of the issue."
}
```

| API ID | Method | Route | Description / Success Response | Error Codes & Rules |
|---|---|---|---|---|
| **API-01** | `GET` | `/api/v1/equipment?available={bool}` | List equipment catalog. Filter by `available` status. Returns `200 OK` array. | `400` malformed boolean (BR-05–07, BR-10) |
| **API-02** | `GET` | `/api/v1/students?search={term}` | List students with optional name/number search. Returns `200 OK` array. | `400` invalid query (BR-01–03) |
| **API-03** | `GET` | `/api/v1/students/{id}` | Get student details by ID. Returns `200 OK` object. | `404` student not found (BR-01–03) |
| **API-04** | `POST` | `/api/v1/students` | Register a new student (`studentNumber`, `fullName`, `contact`). Returns `201 Created` with `Location` header. | `400` blank fields, `409` duplicate student number (BR-01–02, BR-16) |
| **API-05** | `PUT` | `/api/v1/students/{id}` | Update student details (`studentNumber`, `fullName`, `contact`). Returns `200 OK`. | `400` invalid, `404` not found, `409` duplicate (BR-01–03, BR-14) |
| **API-06** | `PATCH` | `/api/v1/students/{id}/eligibility` | Toggle student borrowing eligibility (`{ "isEligible": bool }`). Returns `200 OK`. | `400` invalid, `404` not found (BR-04, BR-08) |
| **API-07** | `GET` | `/api/v1/equipment/{id}` | Get equipment item details by ID. Returns `200 OK` object. | `404` equipment not found (BR-05–07) |
| **API-08** | `POST` | `/api/v1/equipment` | Register new equipment (`equipmentCode`, `name`, `description`). Returns `201 Created` with `Location` header. | `400` invalid, `409` duplicate asset tag (BR-05–06, BR-16) |
| **API-09** | `PUT` | `/api/v1/equipment/{id}` | Update equipment info (`equipmentCode`, `name`, `description`). Protected state cannot be changed. Returns `200 OK`. | `400` invalid/protected fields, `404` not found, `409` duplicate (BR-05–07, BR-14) |
| **API-10** | `POST` | `/api/v1/borrowings` | Issue a single equipment loan (`studentId`, `equipmentId`, `expectedReturnDate`). Returns `201 Created` with `Location` header. | `400` invalid date, `404` missing entity, `409` ineligible / unavailable / limit exceeded (BR-08–11, BR-14–16) |
| **API-11** | `POST` | `/api/v1/checkout-requests` | Atomic multi-item loan checkout (`studentId`, `equipmentIds: [...]`, `expectedReturnDate`). Returns `201 Created`. | `400` <2 items / duplicates, `404` missing, `409` conflict / limit exceeded (BR-08–12, BR-15–16) |
| **API-12** | `POST` | `/api/v1/borrowings/{id}/return` | Process equipment return. Empty body `{}`. Sets return date and marks item available. Returns `200 OK`. | `404` not found, `409` already returned (BR-10, BR-13–14) |
| **API-13** | `GET` | `/api/v1/borrowings/{id}` | Get borrowing record details by ID. Returns `200 OK`. | `404` borrowing not found (BR-14) |
| **API-14** | `GET` | `/api/v1/borrowings` | Query borrowings with `search`, `status` (`Active`/`Returned`/`All`), `sort` (`borrowedDate`/`expectedReturnDate`), `direction` (`asc`/`desc`). Returns `200 OK` array. | `400` unsupported filter/sort parameters (BR-14, BR-17) |
| **API-15** | `GET` | `/api/v1/students/{id}/borrowings` | View complete loan history for a student. Returns `200 OK` array. | `404` student not found (BR-14, BR-19) |
| **API-16** | `GET` | `/api/v1/equipment/{id}/borrowings` | View complete loan history for an equipment item. Returns `200 OK` array. | `404` equipment not found (BR-14, BR-19) |
| **RESET** | `POST` | `/api/v1/testing/reset` | Resets the database to the repeatable acceptance test dataset (S1–S4, E1–E7). Returns `200 OK`. | For automated and manual testing convenience. |

---

## 5. Acceptance Test Suite (T01 – T08) & Repeatable Dataset

### Controlled Dataset Specification (Reference Date: `2026-11-10`)
- **Students:**
  - `S1`: `ST-100`, Ada Cruz, Eligible. Has 1 active loan (`E1`) and 1 returned loan (`E3`).
  - `S2`: `ST-200`, Ben Diaz, Ineligible (`isEligible = false`). 0 active loans.
  - `S3`: `ST-300`, Cara Lim, Eligible. Has 2 active loans (`E4`, `E5`).
  - `S4`: `ST-400`, Dani Ong, Eligible. 0 active loans.
- **Equipment:**
  - `E1`: `EQ-001`, Camera, Unavailable (active loan with `S1`).
  - `E2`: `EQ-002`, Laptop, Available.
  - `E3`: `EQ-003`, Projector, Available (returned by `S1` on 2026-11-08).
  - `E4`: `EQ-004`, Tablet, Unavailable (active loan with `S3`).
  - `E5`: `EQ-005`, Microphone, Unavailable (active loan with `S3`).
  - `E6`: `EQ-006`, Tripod, Available.
  - `E7`: `EQ-007`, Speaker, Available.

### Acceptance Test Matrix
| Test ID | Target Endpoints | Objectives & Verifications |
|---|---|---|
| **T01** | API-01–03, 07, 13–16 | Verify read operations execute independently of Avalonia; OpenAPI schema matches all routes; missing records return `404`; wrong methods return `405`. |
| **T02** | API-04–06 | Create/edit student, toggle eligibility. Verify unique `studentNumber` rejection (`409`), blank name rejection (`400`), and restricted students blocked from borrowing. |
| **T03** | API-07–09 | Create/edit equipment. Verify unique `equipmentCode` rejection (`409`), blank name rejection (`400`), and protection of availability status against direct edits. |
| **T04** | API-10, 12, 13 | Single item borrow and return. Verify expected return date validation (`400`), ineligible borrower rejection (`409`), unavailable item rejection (`409`), and return availability restoration. |
| **T05** | API-10, 11 | Multi-item checkout atomicity. Verify `<2` items rejected (`400`), 3-item quota enforcement (`409`), and atomic rollback (zero partial writes) when one item fails. |
| **T06** | API-14–16 | Query loan histories, case-insensitive search, status filtering (`Active`/`Returned`), and sorting order. |
| **T07** | API-01–16 | Verify Avalonia operates purely as an asynchronous HTTP client, showing loading spinners, error alerts, and auto-refreshing lists upon state changes. |
| **T08** | API-01–16 | Failure diagnostics: distinguish unreachable API (no HTTP response / network exception) from reachable API server errors (`500 InternalServerError`). |

---

## 6. Implementation Baseline Record

| Field | Record Entry |
|---|---|
| **Lab 4 Submitted Commit / Snapshot** | Commit `e83b13a` (`db5f993` merge snapshot). Identified from Git repository log after completing PostgreSQL migrations and use case implementations. |
| **Baseline Limitations** | Direct database connection (`DbContext`) was previously hosted in Avalonia Desktop composition root (`App.axaml.cs`). Desktop was tightly coupled to EF Core. |
| **Lab 5 Revision and Tag** | Tag `lab4-submitted` points to baseline `e83b13a`. Final completed revision is tagged `lab5-submitted`. |
| **Before / After Architectural Boundary** | **Before:** Desktop referenced `EquipmentBorrowing.Infrastructure` directly and instantiated `EquipmentBorrowingDbContext`.<br>**After:** Desktop references `EquipmentBorrowing.Domain` and calls `EquipmentBorrowing.Api` over HTTP via `IApiClient`. Database access is strictly confined behind the API. |
| **Migration & Refactoring Notes** | Preserved existing `PostgreSqlInitialCreate` migration. Added `EquipmentBorrowing.Api` with controllers, Swagger UI, and global error middleware. Created `IApiClient` / `ApiClient` in Desktop. |
| **Reproduction Instructions** | Follow Section 3 above: run database migration, start API at `http://localhost:5000`, open Swagger, and start Desktop application. Reset data via `POST /api/v1/testing/reset`. |

---

## 7. API-to-Use-Case Traceability Matrix

| Lab 4 Use Case | Rules Enforced | Lab 5 Endpoint | Tests | Implementation Reference | Evidence Reference |
|---|---|---|---|---|---|
| **UC-01: Browse Catalog** | BR-05, BR-06, BR-07, BR-10, BR-18, BR-19 | API-01 | T01, T07 | `EquipmentController.GetEquipment()` | Swagger GET `/api/v1/equipment`, Avalonia Equipment Directory View |
| **UC-02: View Available Equipment** | BR-10, BR-18, BR-19 | API-01 | T01, T07 | `EquipmentController.GetEquipment(available: true)` | Swagger GET `/api/v1/equipment?available=true`, Avalonia Directory filter |
| **UC-03: Issue Single Loan** | BR-08, BR-09, BR-10, BR-11, BR-14, BR-15, BR-16, BR-18, BR-19 | API-10, API-13 | T04, T07 | `BorrowingsController.Borrow()`, `BorrowEquipmentService.BorrowAsync()` | POST `/api/v1/borrowings` returns `201 Created` with `Location` header |
| **UC-04: View Active Loans** | BR-14, BR-18, BR-19 | API-14 | T01, T06, T07 | `BorrowingsController.GetBorrowings(status: "Active")` | GET `/api/v1/borrowings?status=Active`, Avalonia Active Borrowings View |
| **UC-05: Return Equipment** | BR-10, BR-13, BR-14, BR-15, BR-16, BR-18, BR-19 | API-12, API-13 | T04, T07 | `BorrowingsController.Return()`, `ReturnEquipmentService.ReturnAsync()` | POST `/api/v1/borrowings/{id}/return` returns `200 OK` |
| **UC-06: Multi-Item Checkout** | BR-08, BR-09, BR-11, BR-12, BR-14, BR-15, BR-16, BR-18, BR-19 | API-11 | T05, T07 | `BorrowingsController.CheckoutMultiple()`, `CheckOutMultipleEquipmentService` | POST `/api/v1/checkout-requests` returns `201 Created` or rolls back |
| **UC-07: View Student Loan History** | BR-14, BR-18, BR-19 | API-02, API-03, API-15 | T01, T06, T07 | `StudentsController.GetStudentBorrowings()` | GET `/api/v1/students/{id}/borrowings` returns full historical array |
| **UC-08: View Equipment Loan History** | BR-14, BR-18, BR-19 | API-01, API-07, API-16 | T01, T06, T07 | `EquipmentController.GetEquipmentBorrowings()` | GET `/api/v1/equipment/{id}/borrowings` returns historical loan records |
| **UC-09: Search & Filter Loans** | BR-17, BR-18, BR-19 | API-14 | T06, T07 | `BorrowingsController.GetBorrowings()` | GET `/api/v1/borrowings?search=...&status=...&sort=...&direction=...` |
| **UC-12: Register Student** | BR-01, BR-02, BR-16, BR-18, BR-19 | API-04 | T02, T07 | `StudentsController.CreateStudent()`, `StudentManagementService` | POST `/api/v1/students` returns `201 Created` with `Location` header |
| **UC-13: Edit Student Info** | BR-01, BR-02, BR-03, BR-14, BR-16, BR-18, BR-19 | API-02, API-03, API-05 | T02, T07 | `StudentsController.UpdateStudent()`, `StudentManagementService` | PUT `/api/v1/students/{id}` returns `200 OK` |
| **UC-14: Toggle Student Eligibility** | BR-04, BR-08, BR-13, BR-14, BR-18, BR-19 | API-02, API-03, API-06 | T02, T07 | `StudentsController.SetEligibility()`, `StudentManagementService` | PATCH `/api/v1/students/{id}/eligibility` returns `200 OK` |
| **UC-15: Register Equipment** | BR-05, BR-06, BR-10, BR-16, BR-18, BR-19 | API-08 | T03, T07 | `EquipmentController.CreateEquipment()`, `EquipmentManagementService` | POST `/api/v1/equipment` returns `201 Created` with `Location` header |
| **UC-16: Edit Equipment Info** | BR-05, BR-06, BR-07, BR-10, BR-14, BR-16, BR-18, BR-19 | API-01, API-07, API-09 | T03, T07 | `EquipmentController.UpdateEquipment()`, `EquipmentManagementService` | PUT `/api/v1/equipment/{id}` returns `200 OK` |

---

## 8. Git Tagging Instructions

To mark the submission milestones in Git:

1. **Tag the Lab 4 baseline:**
   ```powershell
   git tag lab4-submitted e83b13a
   ```

2. **Commit the final Lab 5 changes:**
   ```powershell
   git add README.md
   git commit -m "docs: complete Laboratory Activity 5 documentation in README"
   ```

3. **Tag the completed Lab 5 revision:**
   ```powershell
   git tag lab5-submitted
   ```

4. **Push commits and tags to remote (if applicable):**
   ```powershell
   git push origin main --tags
   ```

---

# Laboratory Activity 6: Automated Verification and Regression Testing

Laboratory Activity 6 adds an automated **xUnit integration, persistence, and contract verification suite** (`tests/EquipmentBorrowing.Tests`) exercising the real ASP.NET Core HTTP pipeline (`WebApplicationFactory<Program>` and actual child-process API restarts) backed by an isolated disposable **PostgreSQL** database (`equipment_borrowing_test`), alongside Desktop HTTP resilience improvements and defect fixes uncovered during testing.

---

## 1. Test Environment & Secret-Free Setup

### Credentials & Configuration
- **No passwords or real user secrets are stored in Git.**
- Both `EquipmentBorrowing.Api` and `EquipmentBorrowing.Tests` resolve PostgreSQL connections from environment variables or local `.NET User Secrets`:
  - `EQUIPMENT_TEST_DB_CONNECTION`: Isolated PostgreSQL test database connection string (used by `PostgresApiFactory` in xUnit).
  - `EQUIPMENT_DB_CONNECTION`: Development PostgreSQL connection string (if `EQUIPMENT_TEST_DB_CONNECTION` is unset, `PostgresApiFactory` derives the connection and targets `Database=equipment_borrowing_test`).
  - Optional local `.NET User Secrets`: `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your-local-conn-string>" --project src/EquipmentBorrowing.Api`

### Setting Test Environment Variables (Example)
```powershell
$env:EQUIPMENT_TEST_DB_CONNECTION="Host=localhost;Port=5432;Database=equipment_borrowing_test;Username=postgres;Password=<your_password>"
```

### Applying Migrations to Development and Test Databases
```powershell
dotnet ef database update --project src/EquipmentBorrowing.Infrastructure --startup-project src/EquipmentBorrowing.Api
```
Note: `PostgresApiFactory.InitializeAsync()` automatically runs `MigrateAsync()` against `equipment_borrowing_test` before executing the integration suite, including the Lab 6 migration `20261201040711_AddNormalizedUniqueIndexes` (`LOWER(BTRIM("StudentNumber"))` and `LOWER(BTRIM("AssetTag"))`).

---

## 2. Deterministic Fixtures & Isolation (`D = 2026-11-10`)

- **Fixed Clock (`FixedTimeProvider`):** Replaces `TimeProvider.System` during automated tests so local calendar date `D` is deterministically `2026-11-10`.
- **Sequential Database Collection (`[Collection("PostgresIntegration")]`):** Prevents concurrent test mutation collisions on `equipment_borrowing_test`.
- **Per-Test / Subcase Reset:** Before each test and subcase (`TC6-E02`), `PostgresApiFactory.ResetControlledDatasetAsync()` truncates `"Borrowings"`, `"Equipment"`, `"Students"` with `RESTART IDENTITY CASCADE` and seeds `S1–S4`, `E1–E7`, and `B1–B4` relative to `D = 2026-11-10`.
- **Fresh Independent PostgreSQL Readbacks:** Every persistence and rollback claim disposes the request scope/context and verifies rows through a new `EquipmentBorrowingDbContext` or `NpgsqlConnection`.

---

## 3. Running the Automated Test Suite

Run all 27 xUnit unit and PostgreSQL/HTTP integration tests:
```powershell
dotnet test --verbosity normal
```

### Test Organization (`tests/EquipmentBorrowing.Tests`)
- **Unit Tests (`BorrowEquipmentServiceTests.cs`, `ReturnEquipmentServiceTests.cs`):** 4 pure application-rule xUnit `[Fact]` tests using in-memory repositories (proves application logic only; does **not** prove PostgreSQL constraints or transactions).
- **Use-Case & Workflow Integration Tests:**
  - `Integration/UseCaseEquipmentAndStudentTests.cs`: `TC6-U01`, `TC6-U02`, `TC6-U12`, `TC6-U13`, `TC6-U14`, `TC6-U15`, `TC6-U16`.
  - `Integration/UseCaseBorrowingAndQueryTests.cs`: `TC6-U03`, `TC6-U04`, `TC6-U05`, `TC6-U06`, `TC6-U07`, `TC6-U08`, `TC6-U09`.
- **Edge, Constraint, Failure & Recovery Tests:**
  - `Integration/EdgeIntegrityAndRecoveryTests.cs`: `TC6-E01`–`TC6-E08` plus `R2_OpenApiDocument_PublishesAllSixteenContractsAndConsistentSchemas`.
  - `TC6-E08` runs both fresh-connection verification and a real child-process stop/restart harness executing the compiled `EquipmentBorrowing.Api.dll` binary against PostgreSQL.

### Limits of Test Doubles
- **In-memory repository unit tests** verify service rules independently of EF Core and database I/O, and cannot substantiate PostgreSQL index or ACID rollback guarantees.
- **`TC6-E07a` (`TransportStubHandler`) and `TC6-E07c` (`CommitAckDropDelegatingHandler`)** simulate socket refusal before HTTP dispatch and response-stream loss after commit dispatch. `TC6-E07c` executes the real API + PostgreSQL commit before dropping the response acknowledgement, then inspects genuine PostgreSQL state without auto-retrying the `POST`.

---

## 4. Manual Acceptance Checks (`MA6-01` & `MA6-02`)

Before finalizing submission, perform the two supervised manual UI checks with `EquipmentBorrowing.Api` and `EquipmentBorrowing.Desktop`:

1. **`MA6-01` — Desktop Responsiveness, Error Distinction & Recovery:**
   - Start PostgreSQL and `EquipmentBorrowing.Api`, then start `EquipmentBorrowing.Desktop`.
   - Click **Refresh** and observe the `"Loading..."` status indicator while UI controls remain responsive.
   - Stop `EquipmentBorrowing.Api` (`Ctrl+C`), click **Refresh** or **Borrow Equipment**, and verify the Desktop displays an unreachable-API message (no bogus HTTP status code).
   - Restart `EquipmentBorrowing.Api`, click **Refresh**, and verify data reloads cleanly.
2. **`MA6-02` — Independent API, OpenAPI & Cross-Client Synchronization:**
   - Run `EquipmentBorrowing.Api` with Desktop closed; open `http://localhost:5000/swagger` and confirm all API-01–16 endpoints and schemas match.
   - Mutate data via Swagger or `curl` (e.g., issue a loan or register a student/equipment item), launch/click **Refresh** in `EquipmentBorrowing.Desktop`, and confirm the UI updates to reflect the PostgreSQL state.
   - Record your observed UI results in [LAB_ACTIVITY_6_EVIDENCE.md](LAB_ACTIVITY_6_EVIDENCE.md).

---

## 5. Traceability, Defects & Submission Evidence

Full details for Lab 6 — including the **Implementation Baseline Record** (authentic Lab 5 baseline commit `3d16e3f`), **Requirements Traceability Matrix (`UC-01`–`UC-16`)**, **API Coverage Check (`API-01`–`API-16`)**, **Test Execution Record (`TC6-U01`–`E08`, `MA6-01`, `MA6-02`)**, and **Defect/Regression Log (`DEF-01`–`DEF-06`)** — are recorded in [LAB_ACTIVITY_6_EVIDENCE.md](LAB_ACTIVITY_6_EVIDENCE.md).

### Final Lab 6 Git Tagging
After completing manual checks `MA6-01`/`MA6-02` and committing all Lab 6 changes:
```powershell
git tag lab6-submitted
git push origin main --tags
```


