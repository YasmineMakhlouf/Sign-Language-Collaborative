// Stores small secrets (the Supabase session) in the iOS Keychain.
// Called from C# (SecureStorage.cs) via [DllImport("__Internal")].
// Items use kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly: not synced to iCloud or restored to other devices.

#import <Foundation/Foundation.h>
#import <Security/Security.h>
#include <stdlib.h>
#include <string.h>

static NSString* const kSawtakService = @"com.sawtakbeidak.securestorage";

static NSMutableDictionary* SawtakBaseQuery(const char* key)
{
    NSMutableDictionary* query = [NSMutableDictionary dictionary];
    query[(__bridge id)kSecClass] = (__bridge id)kSecClassGenericPassword;
    query[(__bridge id)kSecAttrService] = kSawtakService;
    query[(__bridge id)kSecAttrAccount] = [NSString stringWithUTF8String:key];
    return query;
}

extern "C" {

bool SawtakSecureStorage_Set(const char* key, const char* value)
{
    if (key == NULL || value == NULL) return false;

    NSMutableDictionary* query = SawtakBaseQuery(key);
    SecItemDelete((__bridge CFDictionaryRef)query);

    NSData* data = [[NSString stringWithUTF8String:value] dataUsingEncoding:NSUTF8StringEncoding];
    query[(__bridge id)kSecValueData] = data;
    query[(__bridge id)kSecAttrAccessible] = (__bridge id)kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly;
    return SecItemAdd((__bridge CFDictionaryRef)query, NULL) == errSecSuccess;
}

// Returns a malloc'd UTF-8 string (freed by Unity's marshaller) or NULL.
char* SawtakSecureStorage_Get(const char* key)
{
    if (key == NULL) return NULL;

    NSMutableDictionary* query = SawtakBaseQuery(key);
    query[(__bridge id)kSecReturnData] = @YES;
    query[(__bridge id)kSecMatchLimit] = (__bridge id)kSecMatchLimitOne;

    CFTypeRef result = NULL;
    if (SecItemCopyMatching((__bridge CFDictionaryRef)query, &result) != errSecSuccess || result == NULL)
        return NULL;

    NSData* data = (__bridge_transfer NSData*)result;
    NSString* text = [[NSString alloc] initWithData:data encoding:NSUTF8StringEncoding];
    if (text == nil) return NULL;

    const char* utf8 = [text UTF8String];
    char* copy = (char*)malloc(strlen(utf8) + 1);
    strcpy(copy, utf8);
    return copy;
}

void SawtakSecureStorage_Remove(const char* key)
{
    if (key == NULL) return;
    SecItemDelete((__bridge CFDictionaryRef)SawtakBaseQuery(key));
}

}
