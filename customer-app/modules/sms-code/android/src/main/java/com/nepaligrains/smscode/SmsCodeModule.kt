package com.nepaligrains.smscode

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import androidx.core.content.ContextCompat
import com.google.android.gms.auth.api.phone.SmsRetriever
import com.google.android.gms.common.api.CommonStatusCodes
import com.google.android.gms.common.api.Status
import expo.modules.kotlin.modules.Module
import expo.modules.kotlin.modules.ModuleDefinition

/**
 * Waits for one text meant for this app (Google's SMS Retriever). The app never gets permission to read texts: Google Play services
 * hands over only a text that ends in this app's own hash, for five minutes after listening starts.
 */
class SmsCodeModule : Module() {
  private var receiver: BroadcastReceiver? = null

  override fun definition() = ModuleDefinition {
    Name("SmsCode")
    Events("onText")
    Function("listen") { listen() }
    Function("stop") { stop() }
    OnDestroy { stop() }
  }

  @Synchronized
  private fun listen() {
    stop()
    val context = appContext.reactContext?.applicationContext ?: return
    val waiting = object : BroadcastReceiver() {
      override fun onReceive(context: Context, intent: Intent) {
        @Suppress("DEPRECATION") // the typed getter needs Android 13
        val status = intent.extras?.get(SmsRetriever.EXTRA_STATUS) as? Status
        val text = intent.getStringExtra(SmsRetriever.EXTRA_SMS_MESSAGE)
        stop()
        if (status?.statusCode == CommonStatusCodes.SUCCESS && text != null) sendEvent("onText", mapOf("text" to text))
      }
    }
    // Only Play services may send this broadcast, so another app can't pass in a made-up code.
    ContextCompat.registerReceiver(context, waiting, IntentFilter(SmsRetriever.SMS_RETRIEVED_ACTION), SmsRetriever.SEND_PERMISSION, null, ContextCompat.RECEIVER_EXPORTED)
    receiver = waiting
    SmsRetriever.getClient(context).startSmsRetriever().addOnFailureListener { stop() } // no Play services: the code is typed
  }

  @Synchronized
  private fun stop() {
    receiver?.let { appContext.reactContext?.applicationContext?.unregisterReceiver(it) }
    receiver = null
  }
}
