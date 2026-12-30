"""Bound each verification command to its own process group or Windows job."""
import os
import signal
import subprocess
import sys
import time


class Failure(ValueError):
    def __init__(self, reason, exit_code=1):
        super().__init__(reason)
        self.exit_code = exit_code


def require(condition, reason):
    if not condition:
        raise Failure(reason)


def _windows_job(process):
    from ctypes import WinDLL, WinError, get_last_error
    from ctypes.wintypes import BOOL, DWORD, HANDLE, LPCWSTR, LPVOID

    kernel = WinDLL("kernel32", use_last_error=True)
    signatures = (
        ("CreateJobObjectW", [LPVOID, LPCWSTR], HANDLE),
        ("OpenProcess", [DWORD, BOOL, DWORD], HANDLE),
        ("AssignProcessToJobObject", [HANDLE, HANDLE], BOOL),
        ("TerminateJobObject", [HANDLE, DWORD], BOOL),
        ("CloseHandle", [HANDLE], BOOL),
    )
    for name, arguments, result in signatures:
        method = getattr(kernel, name)
        method.argtypes, method.restype = arguments, result

    job = kernel.CreateJobObjectW(None, None)
    if not job:
        raise WinError(get_last_error())
    child = kernel.OpenProcess(0x0100 | 0x0001, False, process.pid)  # SET_QUOTA | TERMINATE
    try:
        if not child or not kernel.AssignProcessToJobObject(job, child):
            raise WinError(get_last_error())
    except BaseException:
        kernel.CloseHandle(job)
        raise
    finally:
        if child:
            kernel.CloseHandle(child)

    def close():
        try:
            if not kernel.TerminateJobObject(job, 124):
                raise WinError(get_last_error())
        finally:
            kernel.CloseHandle(job)

    return close


def launch(command, output, timeout, *, cwd, env=None, expected=0, record=None):
    """Use files so inherited output handles cannot extend the watchdog."""
    output.mkdir(parents=True, exist_ok=False)
    command = [os.fspath(argument) for argument in command]
    windows = os.name == "nt"
    options = ({"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP, "stdin": subprocess.PIPE}
               if windows else {"start_new_session": True, "stdin": subprocess.DEVNULL})
    if windows:
        # The wrapper cannot spawn descendants until the parent has assigned it to the job.
        command = [sys.executable, __file__, "--job-child", *command]
    if record is None:
        record = {}
    record.update(expectedExitCode=expected, timeoutSeconds=timeout)
    started = time.monotonic()
    with (output / "stdout.log").open("wb") as out, (output / "stderr.log").open("wb") as err:
        with subprocess.Popen(command, cwd=cwd, env=env, stdout=out, stderr=err, **options) as child:
            close_job = None
            try:
                if windows:
                    close_job = _windows_job(child)
                    child.stdin.write(b"1")
                    child.stdin.close()
                code = child.wait(timeout=timeout)
                record["childExitCode"] = code
            except subprocess.TimeoutExpired as error:
                raise Failure("timeout", 124) from error
            except KeyboardInterrupt as error:
                raise Failure("cancelled", 130) from error
            finally:
                try:
                    if close_job:
                        close_job()
                    elif windows:
                        if child.poll() is None:
                            child.kill()
                    else:
                        try:
                            os.killpg(child.pid, signal.SIGKILL)
                        except ProcessLookupError:
                            pass
                    child.wait(timeout=5)
                except (OSError, subprocess.TimeoutExpired) as error:
                    # Avoid Popen.__exit__ waiting indefinitely on failed cleanup.
                    child.returncode = 1
                    raise Failure("processCleanupFailed") from error
                finally:
                    record["wallMilliseconds"] = round((time.monotonic() - started) * 1000, 3)
    if expected is not None and code != expected:
        raise Failure("unexpectedCommandExit", code if code > 0 else 1)
    return code


if __name__ == "__main__" and sys.argv[1:2] == ["--job-child"]:
    if sys.stdin.buffer.read(1) != b"1":
        sys.exit(1)
    try:
        sys.exit(subprocess.call(sys.argv[2:], stdin=subprocess.DEVNULL))
    except OSError as error:
        print(error, file=sys.stderr)
        sys.exit(1)
