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
            ConsentRequestParameters parameters = new ConsentRequestParameters.Builder().build();
            info.requestConsentInfoUpdate(activity, parameters, () -> {
                boolean options = info.getPrivacyOptionsRequirementStatus()
                    == ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
                ConsentForm.OnConsentFormDismissedListener done = error -> {
                    boolean allowed = error == null && info.canRequestAds() && allowsStorage(activity);
                    result.complete(error == null, allowed, options);
                };
                if (!review) UserMessagingPlatform.loadAndShowConsentFormIfRequired(activity, done);
                else if (options) UserMessagingPlatform.showPrivacyOptionsForm(activity, done);
                else done.onConsentFormDismissed(null);
            }, error -> result.complete(false, false, false));
        });
    }

    // UMP can permit limited ads after refusal. Require TCF purpose 1 where applicable.
    private static boolean allowsStorage(Activity activity) {
        SharedPreferences tcf = activity.getSharedPreferences(activity.getPackageName() + "_preferences", 0);
        return tcf.getInt("IABTCF_gdprApplies", 0) != 1 ||
            tcf.getString("IABTCF_PurposeConsents", "").startsWith("1");
    }
}
