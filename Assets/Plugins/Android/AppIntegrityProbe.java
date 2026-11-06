package com.projecthollywood.integrity;

import android.content.Context;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.content.pm.Signature;
import android.content.pm.SigningInfo;
import android.os.Build;
import java.util.Base64;

/**
 * Read-only facts about how this installed copy is signed, for the game's tamper check (AppIntegrity.cs). It asks the
 * system's PackageManager about this app only, needs no permission, and sends nothing anywhere. A patched or cloned APK has
 * to be re-signed with a different key, which is what the game compares against the official certificate.
 */
public final class AppIntegrityProbe {
    private AppIntegrityProbe() {}

    /**
     * The installed app's signing certificates, each as Base64 of its DER encoding, comma-separated; "" if they can't be
     * read. Android 9+ (API 28) reads SigningInfo: with several signers, all of them; with one signer, its key rotation
     * history too (each rotation is signed by the previous key, so it can't be forged without the original key).
     */
    public static String signingCertificates(Context context) {
        if (context == null) return "";
        try {
            Signature[] signers = Build.VERSION.SDK_INT >= Build.VERSION_CODES.P ? signers(context) : legacySigners(context);
            if (signers == null) return "";
            StringBuilder out = new StringBuilder();
            for (Signature signer : signers) {
                if (signer == null) continue;
                if (out.length() > 0) out.append(',');
                out.append(Base64.getEncoder().encodeToString(signer.toByteArray()));
            }
            return out.toString();
        } catch (Exception e) {
            return "";
        }
    }

    /** True if the installed copy is marked debuggable. An official release build never is. */
    public static boolean isDebuggable(Context context) {
        if (context == null) return false;
        try {
            return (context.getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0;
        } catch (Exception e) {
            return false;
        }
    }

    private static Signature[] signers(Context context) throws PackageManager.NameNotFoundException {
        PackageInfo info = Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU
                ? context.getPackageManager().getPackageInfo(context.getPackageName(),
                        PackageManager.PackageInfoFlags.of(PackageManager.GET_SIGNING_CERTIFICATES))
                : packageInfoApi28(context, PackageManager.GET_SIGNING_CERTIFICATES);
        SigningInfo signing = info.signingInfo;
        if (signing == null) return null;
        return signing.hasMultipleSigners() ? signing.getApkContentsSigners() : signing.getSigningCertificateHistory();
    }

    // Android 9 to 12: the int-flags overload is the only one there (deprecated from Android 13, used only below it).
    @SuppressWarnings("deprecation")
    private static PackageInfo packageInfoApi28(Context context, int flags) throws PackageManager.NameNotFoundException {
        return context.getPackageManager().getPackageInfo(context.getPackageName(), flags);
    }

    // Android 8.x (API 26-27; the game's minimum is 26): GET_SIGNATURES is the only way there.
    @SuppressWarnings("deprecation")
    private static Signature[] legacySigners(Context context) throws PackageManager.NameNotFoundException {
        PackageInfo info = context.getPackageManager().getPackageInfo(context.getPackageName(), PackageManager.GET_SIGNATURES);
        return info.signatures;
    }
}
