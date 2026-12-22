# Компоненты и лицензии Beast Hub

## Сборка Windows x64

В комплект входят следующие пакеты NuGet. Полные тексты лицензий и уведомления поставщиков находятся в [docs/licenses](docs/licenses). Сохраняйте их вместе с дистрибутивом.

| Компонент | Правообладатель | Лицензия и уведомления |
|---|---|---|
| [CommunityToolkit.Mvvm 8.4.0](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.0) | © .NET Foundation and Contributors | [MIT](docs/licenses/CommunityToolkit-License.txt) · [Уведомления](docs/licenses/CommunityToolkit-Notices.txt) |
| [HidSharp 2.6.4](https://www.nuget.org/packages/HidSharp/2.6.4) | © 2010–2025 James F. Bellinger | [Apache-2.0](docs/licenses/HidSharp-License.txt) |
| [Microsoft.Extensions.DependencyInjection 10.0.4](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection/10.0.4) и [Abstractions 10.0.4](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/10.0.4) | © Microsoft Corporation. All rights reserved. | [MIT](docs/licenses/Dotnet-License.txt) · [Общие уведомления обоих пакетов](docs/licenses/DependencyInjection-Notices.txt) |
| [Microsoft.NETCore.App.Runtime.win-x64 10.0.16](https://www.nuget.org/packages/Microsoft.NETCore.App.Runtime.win-x64/10.0.16), включая System.Text.Json | © Microsoft Corporation, .NET Foundation and Contributors | [MIT](docs/licenses/Dotnet-License.txt) · [Уведомления среды выполнения](docs/licenses/Dotnet-Notices.txt) |
| [Microsoft.WindowsDesktop.App.Runtime.win-x64 10.0.16](https://www.nuget.org/packages/Microsoft.WindowsDesktop.App.Runtime.win-x64/10.0.16), включая WPF и Windows Forms | © Microsoft Corporation, .NET Foundation and Contributors | [MIT](docs/licenses/WindowsDesktop-License.txt) |

Версии среды выполнения относятся к опубликованной автономной сборке. При сборке другой версией SDK сверяйте версии в `BeastHub.deps.json` и обновляйте соответствующие уведомления из NuGet-пакетов.

## Сборка и тестирование

Тестовые проекты используют [xUnit 2.9.3](https://www.nuget.org/packages/xunit/2.9.3) и [xunit.runner.visualstudio 3.1.4](https://www.nuget.org/packages/xunit.runner.visualstudio/3.1.4) под [Apache-2.0](https://licenses.nuget.org/Apache-2.0), © .NET Foundation. [Microsoft.NET.Test.Sdk 17.14.1](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/17.14.1) распространяется под [MIT](https://licenses.nuget.org/MIT), © Microsoft Corporation. Тестовые средства остаются в среде разработки.

Для создания MSI используется [WiX Toolset CLI 5.0.2](https://www.nuget.org/packages/wix/5.0.2), © .NET Foundation and contributors, [MS-RL](https://licenses.nuget.org/MS-RL). Сама утилита в комплект поставки не входит.

## Протокол и обозначения

Beast Hub — независимый проект. Обозначения WLMOUSE и Beast X Max указывают на совместимое оборудование. Права на товарные знаки принадлежат их владельцам.

Команды сверены с публичным Web Hub производителя, протоколами обмена на оборудовании и открытыми реализациями. [Источники, ревизии и условия лицензирования](docs/PROTOCOL.md) приведены для воспроизводимости. Код, изображения и прошивки производителя, а также код сторонних утилит для мышей в дистрибутив не входят.
