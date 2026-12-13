package com.golfie.privacy;

import android.app.Activity;
import android.content.SharedPreferences;
import com.google.android.ump.ConsentForm;
import com.google.android.ump.ConsentInformation;
import com.google.android.ump.ConsentRequestParameters;
import com.google.android.ump.UserMessagingPlatform;

/** The CMP supplies the current consent and region. Golfie never infers them from device settings. */
public final class AdConsent {
    public interface Result {
        void complete(boolean success, boolean allowed, boolean optionsRequired);
    }

    public static void request(Activity activity, boolean review, Result result) {
        activity.runOnUiThread(() -> {
            ConsentInformation info = UserMessagingPlatform.getConsentInformation(activity);
            ConsentForm.OnConsentFormDismissedListener done = error -> {
                boolean options = info.getPrivacyOptionsRequirementStatus()
                    == ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
                boolean allowed = error == null && info.canRequestAds() && allowsStorage(activity, info);
                result.complete(error == null, allowed, options);
            };
            if (review) {
                UserMessagingPlatform.showPrivacyOptionsForm(activity, done);
                return;
            }
            info.requestConsentInfoUpdate(activity, new ConsentRequestParameters.Builder().build(),
                () -> UserMessagingPlatform.loadAndShowConsentFormIfRequired(activity, done),
                error -> result.complete(false, false, false));
        });
    }

    // UMP may allow Google limited ads without the storage permission LevelPlay needs.
    private static boolean allowsStorage(Activity activity, ConsentInformation info) {
        SharedPreferences tcf = activity.getSharedPreferences(activity.getPackageName() + "_preferences", 0);
        switch (tcf.getInt("IABTCF_gdprApplies", -1)) {
            case 0: return true;
            case 1: return tcf.getString("IABTCF_PurposeConsents", "").startsWith("1");
            default: return info.getConsentStatus() == ConsentInformation.ConsentStatus.NOT_REQUIRED;
        }
    }
}
