"""Disposable inputs that prove the same validation paths fail closed."""
import subprocess
import sys

from evidence import check_captures, check_driver, check_samples
from process import Failure, launch, require


def rejected(action, reason, exit_code=1):
    try:
        action()
    except Failure as error:
        require(str(error) == reason and error.exit_code == exit_code, "unexpectedControlFailure")
        return {"rejected": True, "reason": reason, "exitCode": exit_code}
    raise Failure("negativeControlPassed")


def timeout_control(root):
    # A descendant holds an open socket. Losing the connection establishes that it was
    # terminated, even if the OS has not yet reaped its process table entry.
    import socket

    worker = """import socket, sys, time
socket = socket.create_connection(('127.0.0.1', int(sys.argv[1])))
socket.sendall(sys.argv[2].encode())
time.sleep(60)
"""
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        listener.listen()
        listener.settimeout(4)
        port = str(listener.getsockname()[1])
        independent = subprocess.Popen([sys.executable, "-c", worker, port, "independent"],
                                       stdin=subprocess.DEVNULL)
        try:
            with listener.accept()[0] as alive:
                alive.settimeout(4)
                require(alive.recv(32) == b"independent", "unrelatedProcessNotReady")
                parent = """import subprocess, sys
child = subprocess.Popen([sys.executable, '-c', sys.argv[1], sys.argv[2], 'owned'])
child.wait()
"""
                record = {}
                result = rejected(lambda: launch([sys.executable, "-c", parent, worker, port],
                                                root / "timeout-command", 2, cwd=root, record=record),
                                  "timeout", 124)
                with listener.accept()[0] as terminated:
                    terminated.settimeout(4)
                    require(terminated.recv(32) == b"owned" and terminated.recv(1) == b"",
                            "ownedDescendantStillRunning")
                require(independent.poll() is None, "unrelatedProcessWasTerminated")
                return result | {"ownedDescendantTerminated": True, "unrelatedProcessSurvived": True}
        finally:
            if independent.poll() is None:
                independent.kill()
            independent.wait(timeout=5)


def verify(root, managed_evidence):
    capture = root / "Disposable Capture"
    capture.mkdir()
    return {
        "failedCommand": rejected(lambda: launch([sys.executable, "-c", "raise SystemExit(19)"],
                                                 root / "failed-command", 5, cwd=root),
                                  "unexpectedCommandExit", 19),
        "zeroTests": rejected(lambda: managed_evidence(dict(total=0, executed=0, passed=0, failed=0, skipped=0)),
                              "noTestsRan"),
        "missingCapture": rejected(lambda: check_captures(capture, ["triangle.png"]), "missingOrUnexpectedCapture"),
        "wrongBackend": rejected(lambda: check_driver(dict(target="osx-arm64", requestedDriver="metal",
                                                           actualDriver="direct3d12"), "osx-arm64"),
                                 "wrongNativeBackend"),
        "outOfTolerance": rejected(lambda: check_samples([dict(name="sample", expected=[42, 0, 0, 255],
                                                               actual=[45, 0, 0, 255], maxError=0)],
                                                         1, 2, 2), "sampleOutsideTolerance"),
        "ownedTimeout": timeout_control(root),
    }
