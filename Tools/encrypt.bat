openssl enc -base64 -aes-256-cbc -md sha512 -pbkdf2 -iter 100000 -e -in cert/CodeSigning_Cert_HuherkoRemote_Certum.cer -out cert/CodeSigning_Cert_HuherkoRemote_Certum.enc
pause