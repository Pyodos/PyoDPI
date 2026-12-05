#ifndef RUNTIME_POLICY_H
#define RUNTIME_POLICY_H
#include <windows.h>
int runtime_policy_load(const char *filename);
int runtime_policy_enabled(void);
int runtime_policy_check(const char *host, size_t length);
int runtime_policy_start(HANDLE filter);
void runtime_policy_stop(void);
#endif
