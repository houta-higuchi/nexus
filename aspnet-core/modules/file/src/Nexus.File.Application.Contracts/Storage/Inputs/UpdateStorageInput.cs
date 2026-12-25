using System.Text.Json.Serialization;

namespace Nexus.File.Storage;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateStorageInput
{
    private string? _name;
    private string? _provider;
    private string? _location;
    private string? _accessKey;
    private string? _secretKey;

    public UpdateStorageInput()
    {
    }

    public string? Name
    {
        get { return _name; }
        set { _name = value; }
    }

    // 兼容既有调用者回传原配置，更新时仅核对、不修改提供程序与位置。
    public string? Provider
    {
        get { return _provider; }
        set { _provider = value; }
    }

    public string? Location
    {
        get { return _location; }
        set { _location = value; }
    }

    public string? AccessKey
    {
        get { return _accessKey; }
        set { _accessKey = value; }
    }

    public string? SecretKey
    {
        get { return _secretKey; }
        set { _secretKey = value; }
    }
}
