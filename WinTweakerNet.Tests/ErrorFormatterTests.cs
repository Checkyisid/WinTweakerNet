using System.ComponentModel;
using WinTweakerNet.Core;

namespace WinTweakerNet.Tests;

[TestClass]
public sealed class ErrorFormatterTests
{
    private sealed class EmptyMessageException : Exception
    {
        public override string Message => string.Empty;
    }

    private sealed class EmptyWin32Exception : Win32Exception
    {
        public EmptyWin32Exception(int error) : base(error) { }
        public override string Message => string.Empty;
    }

    [TestMethod]
    public void Format_ReturnsMessage_WhenPresent()
    {
        Assert.AreEqual("boom", ErrorFormatter.Format(new InvalidOperationException("boom")));
    }

    [TestMethod]
    public void Format_ReturnsFallback_ForNull()
    {
        Assert.AreEqual(ErrorFormatter.DefaultMessage, ErrorFormatter.Format(null));
        Assert.AreEqual("custom", ErrorFormatter.Format(null, "custom"));
    }

    [TestMethod]
    public void Format_WithEmptyMessage_IncludesTypeAndHResult()
    {
        string text = ErrorFormatter.Format(new EmptyMessageException());

        StringAssert.Contains(text, nameof(EmptyMessageException));
        StringAssert.Contains(text, "0x");
        Assert.IsFalse(string.IsNullOrWhiteSpace(text));
    }

    [TestMethod]
    public void Format_WithEmptyWrapper_UnwrapsBaseExceptionMessage()
    {
        var ex = new Exception(string.Empty, new InvalidOperationException("inner failure"));

        Assert.AreEqual("inner failure", ErrorFormatter.Format(ex));
    }

    [TestMethod]
    public void Format_WithEmptyWin32Message_IncludesNativeErrorCode()
    {
        string text = ErrorFormatter.Format(new EmptyWin32Exception(1051));

        StringAssert.Contains(text, nameof(Win32Exception));
        StringAssert.Contains(text, "1051");
    }

    [TestMethod]
    public void GetErrorCode_ReadsWin32AndHResultCodes()
    {
        Assert.AreEqual(1051, ErrorFormatter.GetErrorCode(new Win32Exception(1051)));
        Assert.AreEqual(5, ErrorFormatter.GetErrorCode(new UnauthorizedAccessException()));
        Assert.AreEqual(0, ErrorFormatter.GetErrorCode(null));
    }
}
