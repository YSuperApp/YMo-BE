"""Probe both processes without sending credentials or using an outbound proxy."""
import os
import urllib.request


if __name__ == "__main__":
    client = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    urls = [f"http://127.0.0.1:{int(os.getenv('PORT', '8080'))}/health"]
    if os.getenv("DriverFace__Provider", "SelfHosted").lower() == "selfhosted":
        urls.append("http://127.0.0.1:8091/health")
    for url in urls:
        with client.open(url, timeout=2) as response:
            if response.status != 200:
                raise SystemExit(1)
