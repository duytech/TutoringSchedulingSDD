## General
- Keep modules, API, class, function small and single-purpose.
- Method names start with a verb that says what the method does (`LockTutorDayAsync`, `BuildTutorDayLockKey`, not `TutorDayAsync`, `TutorDay`). `To…`/`From…` conversions (`ToView`, `FromNote`) are the exception, as in the BCL.
- An injected dependency is named after its type, without the `I`, in camelCase (`ISessionRepository sessionRepository`, `TimeProvider timeProvider`, not `sessions`, `clock`). A `DbContext` is `dbContext`.
- An id is named after what it identifies (`sessionId`, `tutorId`, not `id`), in parameters, lambdas and route templates. The same goes for one-letter method parameters (`session`, not `s`).
- A method that uses only one property of an object takes that property, not the whole object (`ToTimeString(DateTimeOffset source, TimeZoneInfo zone)`, not `GetLocalStartTime(RuleSession session, BookingPolicy policy)`).
- Don't nest logic inside a call's arguments. Give each step its own named variable (build the input, run the check, filter the result), then pass the variable (`conflicts.AddRange(ruleSessionViolations)`, not `conflicts.AddRange(ScheduleRules.Check([...], policy).Where(...))`).
- A variable is named after what it holds (`dayWithRuleSession`, `ruleSessionViolations`), not after how it was built.
- Lambda parameters are named in full like any other parameter (`session => session.Id != ruleSession.Id`, not `s => s.Id != …`).
- LINQ and lambdas are fine; keep each query short enough to read in one or two lines.

## Frontend
- Each component is a folder `<Name>/` with `<Name>.tsx` and `<Name>.css`. Routed pages go in `web/src/pages/`, the rest in `web/src/components/`. Shared styles live in `web/src/styles/global.css`.

## Engineering Mindset
- **Every feature must be testable** — if it cannot be verified immediately after implementation, it is incomplete
- **Clean over clever** — simple readable code that a junior developer can understand is always preferred over clever abstractions

## Development workflow
- Every change needs a task id (a GitHub issue number).
- Git Commit messages should explain what was done and why, Must start with a task id like: 13245 | Do something.
- Branch name must start with a task id.
- Ask me before you commit or push code.