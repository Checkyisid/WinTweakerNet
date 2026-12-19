using WinTweakerNet.Core;

namespace WinTweakerNet.Tests;

[TestClass]
public sealed class ServicesTests
{
    private static ServiceInfo Make(
        string name,
        ServiceState state = ServiceState.Running,
        ServiceStartMode startMode = ServiceStartMode.Automatic,
        bool isProtected = false,
        string displayName = "")
    {
        return new ServiceInfo(
            name,
            displayName.Length > 0 ? displayName : name,
            state,
            startMode,
            "C:\\Windows\\System32\\svchost.exe -k netsvcs",
            isProtected);
    }

    [TestMethod]
    public void ServiceInfo_StatusTextCoversAllStates()
    {
        Assert.AreEqual("Работает", Make("a", ServiceState.Running).StatusText);
        Assert.AreEqual("Запускается", Make("a", ServiceState.StartPending).StatusText);
        Assert.AreEqual("Останавливается", Make("a", ServiceState.StopPending).StatusText);
        Assert.AreEqual("Приостановлена", Make("a", ServiceState.Paused).StatusText);
        Assert.AreEqual("Остановлена", Make("a", ServiceState.Stopped).StatusText);
        Assert.AreEqual("Неизвестно", Make("a", ServiceState.Unknown).StatusText);
    }

    [TestMethod]
    public void ServiceInfo_StartModeTextCoversAllModes()
    {
        Assert.AreEqual("Автоматически", Make("a", startMode: ServiceStartMode.Automatic).StartModeText);
        Assert.AreEqual("Авто (отложенный запуск)", Make("a", startMode: ServiceStartMode.DelayedAutomatic).StartModeText);
        Assert.AreEqual("Вручную", Make("a", startMode: ServiceStartMode.Manual).StartModeText);
        Assert.AreEqual("Отключена", Make("a", startMode: ServiceStartMode.Disabled).StartModeText);
        Assert.AreEqual("Загрузочный", Make("a", startMode: ServiceStartMode.Boot).StartModeText);
        Assert.AreEqual("Системный", Make("a", startMode: ServiceStartMode.System).StartModeText);
    }

    [TestMethod]
    public void ServiceInfo_IsActive_MatchesStates()
    {
        Assert.IsTrue(Make("a", ServiceState.Running).IsActive);
        Assert.IsTrue(Make("a", ServiceState.StopPending).IsActive);
        Assert.IsTrue(Make("a", ServiceState.Paused).IsActive);
        Assert.IsFalse(Make("a", ServiceState.Stopped).IsActive);
        Assert.IsFalse(Make("a", ServiceState.Unknown).IsActive);
    }

    [TestMethod]
    public void FilterServices_AppliesFiltersAndSearch()
    {
        var services = new List<ServiceInfo>
        {
            Make("RunningSvc", ServiceState.Running, ServiceStartMode.Automatic, false, "Active Service"),
            Make("StoppedSvc", ServiceState.Stopped, ServiceStartMode.Manual, false, "Idle Service"),
            Make("ProtectedSvc", ServiceState.Running, ServiceStartMode.Automatic, true, "System Core"),
            Make("DisabledSvc", ServiceState.Stopped, ServiceStartMode.Disabled, false, "Off Service")
        };

        Assert.HasCount(4, ServicesManager.FilterServices(services, null, 0));
        CollectionAssert.AreEquivalent(
            new[] { "RunningSvc", "ProtectedSvc" },
            ServicesManager.FilterServices(services, null, 1).Select(item => item.ServiceName).ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "RunningSvc", "StoppedSvc", "DisabledSvc" },
            ServicesManager.FilterServices(services, null, 2).Select(item => item.ServiceName).ToArray());
        Assert.AreEqual("DisabledSvc", ServicesManager.FilterServices(services, null, 3).Single().ServiceName);
        Assert.AreEqual("StoppedSvc", ServicesManager.FilterServices(services, "idle", 0).Single().ServiceName);
        Assert.AreEqual("ProtectedSvc", ServicesManager.FilterServices(services, "CORE", 0).Single().ServiceName);
    }

    [TestMethod]
    public void IsProtectedService_IsCaseInsensitive()
    {
        Assert.IsTrue(ServicesManager.IsProtectedService("RpcSs"));
        Assert.IsTrue(ServicesManager.IsProtectedService("rpcsS"));
        Assert.IsFalse(ServicesManager.IsProtectedService("MyCustomService"));
    }

    [TestMethod]
    public void ExecutablePath_ParsesQuotedAndUnquotedPaths()
    {
        Assert.AreEqual(
            @"C:\Program Files\My App\service.exe",
            ServicesManager.ExecutablePath("\"C:\\Program Files\\My App\\service.exe\" -k run"));
        Assert.AreEqual(
            @"C:\Program Files\My App\service.exe",
            ServicesManager.ExecutablePath("C:\\Program Files\\My App\\service.exe -k run"));
        Assert.IsNull(ServicesManager.ExecutablePath("   "));
    }

    [TestMethod]
    public void ExpandImagePath_ExpandsSystemRootAndFolders()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        Assert.AreEqual(string.Empty, ServicesManager.ExpandImagePath(null));
        Assert.AreEqual(string.Empty, ServicesManager.ExpandImagePath("  "));
        Assert.AreEqual(
            Path.Combine(windows, "System32\\svchost.exe"),
            ServicesManager.ExpandImagePath(@"\SystemRoot\System32\svchost.exe"));
        Assert.AreEqual(
            Path.Combine(windows, "System32\\svchost.exe"),
            ServicesManager.ExpandImagePath(@"System32\svchost.exe"));
    }

    [TestMethod]
    public void ServiceException_StoresCode()
    {
        var ex = new ServiceException("failed", 1051);

        Assert.AreEqual(1051, ex.Code);
        Assert.AreEqual("failed", ex.Message);
    }
}
