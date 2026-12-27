# Таймер на Rattle

В [timer.rt](timer.rt) используется [диалект Rust языка Rattle](https://github.com/anthropics/rattle/blob/3237c1496bb7566637d2bacf51c67d8c984d4e56/rattle/tests/dialect/README.md). Один процесс читает команды из стандартного ввода до закрытия потока. Каждая строка получает ответ вида `paused 1 58750` — состояние, выбранные минуты и оставшееся время в миллисекундах.

Команда `set N` принимает от 1 до 99 минут в состояниях `idle` и `finish`. В командах `start N`, `pause N`, `tick N` и `reset N` число N обозначает миллисекунды с запуска приложения по монотонным часам. Сброс сохраняет выбранную длительность. Начальное значение — 25 минут.

## Windows · совместимая сборка Rattle-Rust

Официальный компилятор Rattle поддерживает только Linux x86-64. Для Windows скрипт убирает из исходника первую строку `#![dialect(Rust)]` и компилирует остальной код через `rustc`. Полученный файл не проходил компиляцию или формальную проверку средствами Rattle.

Нужны Rust с поддержкой редакции 2024 для x86_64-pc-windows-msvc, инструменты сборки MSVC и Windows SDK. Для проверки нужен Node.js. Выполните из корня проекта в PowerShell.

```powershell
& .\rattle\build.ps1
node --test .\rattle\timer.test.js
```

Файл `rattle/timer.exe` работает через стандартные потоки. Графический интерфейс собирается отдельно из корня проекта.

## Linux x86-64 · компилятор Anthropic

Этот вариант на Windows не запускался. Скрипт использует режим `--unproved`, без проверки доказательств. Следуйте [инструкции Anthropic](https://github.com/anthropics/rattle/blob/3237c1496bb7566637d2bacf51c67d8c984d4e56/rattle/README.md#building-from-source) для установки зависимостей. Для сборки самого компилятора нужны AVX2, 32 ГиБ памяти, Bazelisk с командой `bazel`, GCC и rustup. На 12 ядрах разработчики оценивают эту сборку в 4–6 часов.

Из корня проекта на Linux выполните следующие команды. В переменной `upstream` укажите свободный путь к отдельному каталогу.

```bash
upstream="$HOME/anthropic-rattle"
git clone https://github.com/anthropics/rattle.git "$upstream"
git -C "$upstream" checkout --detach 3237c1496bb7566637d2bacf51c67d8c984d4e56
(cd "$upstream/antt" && rustup target add x86_64-unknown-linux-musl)
(cd "$upstream/rattle" && ./bootstrap.sh)
bash rattle/build-linux.sh "$upstream/rattle"
node --test rattle/timer.test.js
```

Скрипт собирает консольный файл `rattle/timer-linux`. Для интерактивной проверки годится тот же тест, что и на Windows.
