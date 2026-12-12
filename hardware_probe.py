"""Windows RAM and CUDA execution probe. Requires only the Python standard library."""

import ctypes as c
import shutil
import time


class MemoryStatus(c.Structure):
    _fields_ = [
        ("length", c.c_uint32), ("load", c.c_uint32),
        ("total", c.c_uint64), ("available", c.c_uint64),
        ("total_page", c.c_uint64), ("available_page", c.c_uint64),
        ("total_virtual", c.c_uint64), ("available_virtual", c.c_uint64),
        ("available_extended", c.c_uint64),
    ]


def main():
    memory = MemoryStatus()
    memory.length = c.sizeof(memory)
    if not c.windll.kernel32.GlobalMemoryStatusEx(c.byref(memory)):
        raise OSError("GlobalMemoryStatusEx failed")
    print(f"RAM: {memory.total / 2**30:.2f} GiB total, {memory.available / 2**30:.2f} GiB available")
    print(f"Disk: {shutil.disk_usage('.').free / 2**30:.2f} GiB free")

    cuda = c.WinDLL("nvcuda.dll")

    def call(name, *args):
        error = getattr(cuda, name)(*args)
        if error:
            raise RuntimeError(f"{name} returned CUDA error {error}")

    call("cuInit", 0)
    version, device = c.c_int(), c.c_int()
    call("cuDriverGetVersion", c.byref(version))
    call("cuDeviceGet", c.byref(device), 0)
    print(f"CUDA driver API version: {version.value}")
    context, module, function = c.c_void_p(), c.c_void_p(), c.c_void_p()
    address = c.c_uint64()
    call("cuCtxCreate_v2", c.byref(context), 0, device)
    try:
        ptx = b"""
.version 7.0
.target sm_80
.address_size 64
.visible .entry store_answer(.param .u64 destination)
{
    .reg .u64 pointer;
    .reg .u32 answer;
    ld.param.u64 pointer, [destination];
    mov.u32 answer, 42;
    st.global.u32 [pointer], answer;
    ret;
}
"""
        started = time.perf_counter()
        call("cuModuleLoadData", c.byref(module), c.c_char_p(ptx))
        call("cuModuleGetFunction", c.byref(function), module, c.c_char_p(b"store_answer"))
        call("cuMemAlloc_v2", c.byref(address), c.c_size_t(4))
        parameters = (c.c_void_p * 1)(c.addressof(address))
        call("cuLaunchKernel", function, 1, 1, 1, 1, 1, 1, 0, c.c_void_p(), parameters, c.c_void_p())
        answer = c.c_uint32()
        call("cuMemcpyDtoH_v2", c.byref(answer), address, c.c_size_t(4))
        if answer.value != 42:
            raise RuntimeError(f"Incorrect GPU result: {answer.value}")
        print(f"CUDA kernel returned {answer.value} in {time.perf_counter() - started:.3f} s including PTX compilation")
    finally:
        call("cuCtxDestroy_v2", context)


if __name__ == "__main__":
    main()
