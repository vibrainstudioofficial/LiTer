package com.termul.app

import android.content.Context
import android.os.Environment
import com.termux.terminal.TerminalSession
import com.termux.terminal.TerminalSessionClient
import java.io.File

/**
 * Launches a Debian ARM64 bash session inside PRoot using native binaries
 * packaged in jniLibs/arm64-v8a (libproot.so + libproot-loader.so).
 */
class ProotSessionFactory(
    private val context: Context,
    private val bootstrapManager: DebianBootstrapManager,
    private val clipboardBridge: ClipboardBridgeServer
) {

    fun createSession(client: TerminalSessionClient): TerminalSession {
        val nativeLibDir = File(context.applicationInfo.nativeLibraryDir)
        val prootBin = File(nativeLibDir, "libproot.so")
        val prootLoader = File(nativeLibDir, "libproot-loader.so")
        val prootLoader32 = File(nativeLibDir, "libproot-loader32.so")
        val rootfs = bootstrapManager.rootfsDir

        val prootTmpDir = File(context.cacheDir, "proot-tmp").apply { mkdirs() }

        // If libproot.so is missing (e.g. dev build before fetching PRoot binaries),
        // fall back cleanly to Android /system/bin/sh with a clear diagnostic message.
        if (!prootBin.exists() || !rootfs.exists()) {
            val msg = buildString {
                append("echo '[liter] Notice: ")
                if (!prootBin.exists()) append("libproot.so not bundled in jniLibs/arm64-v8a. ")
                if (!rootfs.exists()) append("Debian rootfs not extracted yet. ")
                append("Running fallback /system/bin/sh.'; exec /system/bin/sh")
            }
            return TerminalSession(
                "/system/bin/sh",
                context.filesDir.absolutePath,
                arrayOf("sh", "-c", msg),
                buildFallbackEnv(),
                TRANSCRIPT_ROWS,
                client
            )
        }

        val args = buildProotArgs(rootfs, listOf("/bin/bash", "--login"))
        val env = buildProotEnv(nativeLibDir, prootTmpDir, prootLoader, prootLoader32)

        return TerminalSession(
            prootBin.absolutePath,
            context.filesDir.absolutePath,
            args.toTypedArray(),
            env.toTypedArray(),
            TRANSCRIPT_ROWS,
            client
        )
    }

    private fun buildProotArgs(rootfs: File, command: List<String>): MutableList<String> {
        // NOTE: TerminalSession passes args[] directly as argv[] to execvp(),
        // so args[0] MUST be argv[0] ("proot") — otherwise getopt() skips args[0]
        // and "--link2symlink" would be silently ignored!
        val args = mutableListOf(
            "proot",
            "--link2symlink",
            "-0",
            "-r", rootfs.absolutePath,
            "-b", "/dev",
            "-b", "/proc",
            "-b", "/sys",
            "-b", "${File(rootfs, "tmp").absolutePath}:/dev/shm"
        )

        // Bind Android shared storage to /sdcard if accessible
        val sdcard = Environment.getExternalStorageDirectory()
        if (sdcard != null && sdcard.exists()) {
            args.add("-b")
            args.add("${sdcard.absolutePath}:/sdcard")
        }

        // Launch clean Linux environment inside Debian ARM64
        args.addAll(
            listOf(
                "-w", "/root",
                "/usr/bin/env", "-i",
                "HOME=/root",
                "USER=root",
                "TERM=xterm-256color",
                "COLORTERM=truecolor",
                "LANG=C.UTF-8",
                "LC_ALL=C.UTF-8",
                "PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin",
                "TERMUL_CLIP_PORT=${clipboardBridge.awaitPort()}",
                "TERMUL_CLIP_TOKEN=${clipboardBridge.token}"
            )
        )
        args.addAll(command)
        return args
    }

    private fun buildProotEnv(
        nativeLibDir: File,
        prootTmpDir: File,
        prootLoader: File,
        prootLoader32: File
    ): MutableList<String> {
        val env = mutableListOf(
            "PROOT_TMP_DIR=${prootTmpDir.absolutePath}",
            "TMPDIR=${prootTmpDir.absolutePath}",
            "LD_LIBRARY_PATH=${nativeLibDir.absolutePath}",
            "TERM=xterm-256color"
        )
        if (prootLoader.exists()) {
            env.add("PROOT_LOADER=${prootLoader.absolutePath}")
        }
        if (prootLoader32.exists()) {
            env.add("PROOT_LOADER_32=${prootLoader32.absolutePath}")
        }
        return env
    }

    private fun buildFallbackEnv(): Array<String> = arrayOf(
        "HOME=${context.filesDir.absolutePath}",
        "TERM=xterm-256color",
        "PATH=/system/bin:/system/xbin",
        "TERMUL_CLIP_PORT=${clipboardBridge.awaitPort()}",
        "TERMUL_CLIP_TOKEN=${clipboardBridge.token}"
    )

    companion object {
        private const val TRANSCRIPT_ROWS = 2000
    }
}
