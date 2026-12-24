"""管理员在初次部署时执行。仅修改本机指定端口的 SigNoz。"""
from getpass import getpass
import sys

from signoz import Api


if __name__ == "__main__":
    api = Api(int(sys.argv[1]) if len(sys.argv) > 1 else 8080)
    admin = api.login(input("管理员邮箱 "), getpass("管理员密码 "))
    admin.apply_retention()
    print("实际保留天数", admin.retention())
