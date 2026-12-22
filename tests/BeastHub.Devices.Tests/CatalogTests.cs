using BeastHub.Devices;

namespace BeastHub.Devices.Tests;

public class CatalogTests
{
    [Theory]
    [InlineData("36A7","A880","","BEAST X MAX","WLX_MAX")]
    [InlineData("36a7","a881","","BEAST X MAX","WLX_MAX")]
    [InlineData("36A7","A885","","BEAST X MINI","WL")]
    [InlineData("36A7","A882","BEAST MAX","1K Receiver",null)]
    [InlineData("36A7","A863","","HUAN / HUAN M Receiver",null)]
    [InlineData("046D","FFFF","PRO X2 Superstrike","PRO X2 SUPERSTRIKE","superstrike")]
    [InlineData("046D","FFFF","PRO X SUPERLIGHT 2","PRO X SUPERLIGHT 2","superlight2")]
    [InlineData("046D","C548","USB Receiver","USB Receiver",null)]
    [InlineData("EEEE","A880","","EEEE:A880",null)]
    public void ModelRequiresMatchingVendor(string vendor,string product,string name,string expected,string? key)
    {
        var item=MouseCatalog.Identify($"HID#VID_{vendor}&PID_{product}&MI_00#","",name)!;
        Assert.Equal(expected,item.Model);
        Assert.Equal(key,item.Artwork);
        Assert.Equal(expected=="BEAST X MAX",item.IsMax);
    }

    [Fact]
    public void IgnoreKeyboardMouseCollection()
        =>Assert.Null(MouseCatalog.Identify("VID_320F&PID_5055","","Rainy 75"));

    [Fact]
    public void RejectsMalformedDeviceId()
        =>Assert.Null(MouseCatalog.Identify("VID_36A7&PID_A8801"));
}
