package com.nomansland;

// Loads the Epic Online Services library from the app's own lib folder.
// Calling java.lang.System.loadLibrary straight from C# (JNI, no Java caller) uses the system library namespace,
// where Android 10+ cannot see app libraries: "dlopen failed: library libEOSSDK.so not found".
// Called from this class, the app's class loader (and its lib folder) is used.
public final class EosLoader
{
    public static void load()
    {
        System.loadLibrary("EOSSDK");
    }
}
