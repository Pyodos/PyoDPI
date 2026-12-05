#ifndef GENERAL_DNS_H
#define GENERAL_DNS_H
#include "windivert.h"
int general_dns_public_query(const unsigned char *data, unsigned int length);
int general_dns_response(unsigned char *packet, UINT length, UINT capacity, const unsigned char *answer, UINT answer_length, WINDIVERT_ADDRESS *address);
int general_dns_start(HANDLE filter);
int general_dns_submit(const void *packet, UINT length, const WINDIVERT_ADDRESS *address);
void general_dns_stop(void);
#endif
