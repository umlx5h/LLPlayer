using System.Windows;

// 仅向测试项目开放内部候选排序与诊断逻辑。
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("FlyleafLibTests")]

[assembly: ThemeInfo(
    ResourceDictionaryLocation.None, //where theme specific resource dictionaries are located
                                     //(used if a resource is not found in the page,
                                     // or application resource dictionaries)
    ResourceDictionaryLocation.SourceAssembly //where the generic resource dictionary is located
                                              //(used if a resource is not found in the page,
                                              // app, or any theme specific resource dictionaries)
)]
