# Задача 4

## Було

Валідатор для `exam_session_broken.json` має показати три навмисно внесені помилки:

- Невідома подія: у переході використано `Timeout`, але ця подія не оголошена у списку `events`.
- Недосяжний стан: `Archived` оголошено у `states`, але з початкового стану `NotStarted` до нього немає шляху.
- Конфліктний перехід: для пари `(InProgress, Cancel)` задано два різні цільові стани: `Cancelled` і `Submitted`.

## Стало

Зміни в `exam_session_fixed.json`:

- Перехід із подією `Timeout` видалено, тому що в моделі іспиту вже є оголошена подія `Cancel` для переривання сесії.
- Дублікат переходу `(InProgress, Cancel)` до `Submitted` видалено. Залишено один детермінований результат: `Cancelled`.
- Додано подію `Archive` і перехід `Graded --Archive--> Archived`, тому стан `Archived` став досяжним.

## Результати перевірки

Фактичний результат до виправлення:

```text
Model: exam_session_broken.json
Validation FAILED:
 - [ref] transition #4: unknown event 'Timeout'
 - [det] transition #6: conflict for (InProgress,Cancel), targets 'Cancelled' and 'Submitted'
 - [reach] unreachable state: Archived
```

Фактичний результат після виправлення:

```text
Model: exam_session_fixed.json
Validation OK: model passed semantic checks.
```
