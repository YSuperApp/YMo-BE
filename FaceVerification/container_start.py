"""Supervise the API and loopback-only face worker in a single container."""
import os
from pathlib import Path
import signal
import subprocess
import sys
import threading
import time


def supervise(commands, environment):
    stopping = threading.Event()
    children = []
    previous = {}
    for sig in (signal.SIGTERM, signal.SIGINT):
        previous[sig] = signal.signal(sig, lambda *_: stopping.set())
    try:
        for command, directory in commands:
            children.append(subprocess.Popen(command, cwd=directory, env=environment))
        while not stopping.wait(0.25):
            if any(child.poll() is not None for child in children):
                print("A backend process exited; stopping the container.", file=sys.stderr)
                return 1
        return 0
    finally:
        for child in children:
            if child.poll() is None:
                child.terminate()
        deadline = time.monotonic() + 10
        for child in children:
            try:
                child.wait(timeout=max(0.01, deadline - time.monotonic()))
            except subprocess.TimeoutExpired:
                child.kill()
                child.wait()
        for sig, handler in previous.items():
            signal.signal(sig, handler)


def main():
    root = Path(__file__).resolve().parent
    # Administrative CLI commands do not need an inference worker.
    if len(sys.argv) > 1:
        os.execvp("dotnet", ["dotnet", str(root / "YMo-BE.dll"), *sys.argv[1:]])
    environment = os.environ.copy()
    port = int(environment.get("PORT", "8080"))
    if not 1 <= port <= 65535 or port == 8091:
        raise ValueError("PORT must be a valid public port other than 8091.")
    environment["ASPNETCORE_URLS"] = f"http://0.0.0.0:{port}"
    commands = []
    if environment.get("DriverFace__Provider", "SelfHosted").lower() == "selfhosted":
        token = environment.get("DriverFace__ServiceToken", "")
        if len(token) < 32:
            raise ValueError("Set DriverFace__ServiceToken to a secret of at least 32 characters.")
        environment["FACE_SERVICE_TOKEN"] = token
        environment["DriverFace__ServiceUrl"] = "http://127.0.0.1:8091/"
        commands.append(([sys.executable, "-m", "uvicorn", "app:app", "--host", "127.0.0.1",
                          "--port", "8091", "--workers", "1", "--limit-concurrency", "4",
                          "--no-access-log"], root / "face-service"))
    commands.append((["dotnet", str(root / "YMo-BE.dll")], root))
    return supervise(commands, environment)


if __name__ == "__main__":
    raise SystemExit(main())
